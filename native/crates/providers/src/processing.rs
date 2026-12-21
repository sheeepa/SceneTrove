//! Flat, exclusive output packages. Rewrite only the references this reader can verify.
use crate::{exchange::Local, obj::map_name};
use serde_json::Value;
use shijing_application::{
    formats::{Inputs, Inspect, Reader, resolve},
    media::ImageDecoder,
    processing::Processor,
};
use shijing_domain::{
    Result as AppResult,
    outputs::*,
    production::{Recipe, safe_filename},
    representation::Format,
};
use std::collections::{BTreeMap, HashSet};

pub struct Composer(pub fn(&[u8]) -> AppResult<Digest>);
struct Virtual<'a> {
    root: &'a str,
    files: &'a [Output],
    seen: HashSet<String>,
    free: usize,
}
impl Inputs for Virtual<'_> {
    fn read(&mut self, base: &str, path: &str, _: &str) -> Inspect<Option<Vec<u8>>> {
        let owner = if base.is_empty() { self.root } else { base };
        let key = resolve(owner, path)?;
        let entry = self
            .files
            .iter()
            .find(|v| v.item.name == key)
            .ok_or("missingReference")?;
        self.free = self.free.checked_sub(entry.data.len()).ok_or("budget")?;
        self.seen.insert(key);
        Ok(Some(entry.data.clone()))
    }
}
fn ext(key: &str) -> Inspect<String> {
    Ok(key.rsplit_once('.').ok_or("name")?.1.to_ascii_lowercase())
}
fn rename_gl(input: &Blob, files: &BTreeMap<String, String>) -> Inspect<Vec<u8>> {
    let mut file: Value = serde_json::from_slice(&input.content).map_err(|_| "invalidJson")?;
    for table in ["buffers", "images"] {
        if let Some(rows) = file.get_mut(table).and_then(Value::as_array_mut) {
            for row in rows {
                let Some(uri) = row["uri"].as_str() else {
                    continue;
                };
                if uri.starts_with("data:") {
                    continue;
                }
                let key = resolve(&input.key, uri)?;
                let name = files.get(&key).ok_or("missingReference")?;
                row["uri"] = Value::String(name.replace(' ', "%20"));
            }
        }
    }
    serde_json::to_vec(&file).map_err(|_| "invalidJson")
}
fn rename_obj(input: &Blob, files: &BTreeMap<String, String>, library: bool) -> Inspect<Vec<u8>> {
    let data = std::str::from_utf8(&input.content).map_err(|_| "textEncoding")?;
    let mut result = String::new();
    for line in data.lines() {
        let clean = line
            .trim_start_matches('\u{feff}')
            .split('#')
            .next()
            .unwrap_or_default()
            .trim();
        let (op, tail) = clean.split_once(char::is_whitespace).unwrap_or((clean, ""));
        let args = tail.trim();
        let replace = |raw: &str| -> Inspect<String> {
            let key = resolve(&input.key, &raw.trim_matches('"').replace('\\', "/"))?;
            let name = files.get(&key).ok_or("missingReference")?;
            if name.contains(' ') {
                return Err("name");
            }
            Ok(name.clone())
        };
        if !library && op == "mtllib" {
            let members = args.split_ascii_whitespace().collect::<Vec<_>>();
            let names = if members
                .iter()
                .all(|n| n.to_ascii_lowercase().ends_with(".mtl"))
            {
                members
                    .iter()
                    .map(|n| replace(n))
                    .collect::<Inspect<Vec<_>>>()?
            } else {
                vec![replace(args)?]
            };
            result.push_str("mtllib ");
            result.push_str(&names.join(" "));
        } else if library
            && (op.starts_with("map_") || matches!(op, "bump" | "norm" | "disp" | "decal" | "refl"))
        {
            let file = map_name(args).ok_or("missingReference")?;
            let options = args
                .strip_suffix(file)
                .or_else(|| args.strip_suffix(&format!("\"{file}\"")))
                .ok_or("missingReference")?;
            result.push_str(op);
            result.push(' ');
            result.push_str(options);
            result.push_str(&replace(file)?);
        } else {
            if matches!(op, "call" | "csh" | "shadow_obj" | "trace_obj" | "maplib") {
                return Err("unsupportedGeometry");
            }
            result.push_str(line);
        }
        result.push('\n');
    }
    Ok(result.into_bytes())
}
fn file_order(blob: &Blob) -> u8 {
    match blob.role.as_str() {
        "main" => 2,
        "material" => 1,
        _ => 0,
    }
}
impl Composer {
    pub(super) fn output(
        &self,
        item: &Input,
        b: &Blob,
        name: String,
        kind: &str,
        data: Vec<u8>,
        metadata: (Vec<String>, String),
    ) -> Inspect<Output> {
        if !safe_filename(&name) {
            return Err("name");
        }
        let hash = (self.0)(&data).map_err(|_| "invalidOutput")?;
        Ok(Output {
            item: Artifact {
                role: kind.into(),
                name,
                before: b.key.clone(),
                source_digest: b.digest,
                input: item.pick,
                digest: hash,
                bytes: data.len() as u64,
                needs: metadata.0,
                note: metadata.1,
            },
            data,
        })
    }
    fn copies(&self, bundle: &mut Bundle, i: &Input, decoder: &dyn ImageDecoder) -> Inspect<()> {
        let f = Format::candidate(&i.asset.key).ok_or("unsupportedFormat")?;
        if f == Format::Unreal
            || (matches!(f, Format::Fbx | Format::Glb) && !i.dependencies.is_empty())
        {
            bundle.skipped.push(i.pick);
            return Ok(());
        }
        let root = format!("{}.{}", i.stem, ext(&i.original.key)?);
        let mut files = BTreeMap::new();
        let mut parts = i.dependencies.iter().collect::<Vec<_>>();
        parts.sort_by_key(|b| file_order(b));
        for (k, b) in parts.iter().enumerate() {
            let filename = format!("{}_{:02}_{}.{}", i.stem, k + 1, b.role, ext(&b.key)?);
            if !safe_filename(&filename) || files.insert(b.key.clone(), filename).is_some() {
                return Err("name");
            }
        }
        let first = bundle.files.len();
        let mut done = vec![];
        for b in parts {
            let name = files.get(&b.key).ok_or("missingReference")?.clone();
            let library = b.role == "material";
            let bytes = if library {
                rename_obj(b, &files, true)?
            } else {
                b.content.clone()
            };
            let requires = if library { done.clone() } else { vec![] };
            done.push(name.clone());
            bundle
                .insert(self.output(i, b, name, &b.role, bytes, (requires, String::new()))?)
                .map_err(|_| "budget")?;
        }
        let data = match f {
            Format::Gltf => rename_gl(&i.original, &files)?,
            Format::Obj => rename_obj(&i.original, &files, false)?,
            _ => i.original.content.clone(),
        };
        let mut io = Virtual {
            root: &root,
            files: &bundle.files[first..],
            seen: HashSet::new(),
            free: 96 << 20,
        };
        let parsed = Local.inspect(f, &data, &mut io, decoder)?;
        if !matches!(parsed.facts.status.as_str(), "ready" | "implicitScene")
            || io.seen.len() != files.len()
        {
            return Err("missingReference");
        }
        if bundle.before.is_empty()
            && let Some(image) = parsed.png
        {
            bundle.before = image.clone();
            bundle.after = image;
        }
        let note = if i.dependencies.is_empty() {
            "copy"
        } else {
            "relinked"
        };
        bundle
            .insert(self.output(i, &i.original, root, "main", data, (done, note.into()))?)
            .map_err(|_| "budget")
    }
}
impl Processor for Composer {
    fn prepare(
        &self,
        items: &[Input],
        policy: &Recipe,
        steps: &Steps,
        decoder: &dyn ImageDecoder,
    ) -> Inspect<Bundle> {
        let mut set = Bundle::default();
        if let Some(m) = &steps.masks {
            self.pack(&mut set, items, m, policy, decoder)?
        }
        if let Some(n) = &steps.normal {
            self.normal(&mut set, items, n, policy, decoder)?
        }
        if steps.copies {
            for item in items {
                self.copies(&mut set, item, decoder)?;
            }
        }
        Ok(set)
    }
}
