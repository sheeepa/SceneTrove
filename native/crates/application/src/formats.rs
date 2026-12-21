//! Only the host resolves companions. A reader receives bounded bytes, never a filesystem path.
use crate::{
    library::Link,
    media::{Access, ImageDecoder, Package},
};
use shijing_domain::{Error, Result, catalog::Asset, representation::*};
use std::sync::Arc;

pub const REVISION: u32 = 1;
pub const RENDERER: &str = "local-soft-1/iso-1/384";
pub const MAX_DEPENDENCIES: usize = 128;
pub const MAX_BYTES: usize = 96 * 1024 * 1024;
pub const MAX_FILE: usize = 48 * 1024 * 1024;
pub const MAX_TRIANGLES: usize = 500_000;
pub const MAX_PIXELS: usize = 16_777_216;
pub type Inspect<T> = std::result::Result<T, &'static str>;
pub struct Report {
    pub facts: Facts,
    pub png: Option<Vec<u8>>,
    pub reason: &'static str,
}
impl Report {
    fn failed(why: &'static str) -> Self {
        Self {
            facts: Facts {
                status: why.into(),
                ..Facts::default()
            },
            png: None,
            reason: why,
        }
    }
}
pub struct Observation {
    pub report: Report,
    pub references: Vec<Dependency>,
    pub content: Option<[u8; 32]>,
    pub image: Option<[u8; 32]>,
    pub cache_key: [u8; 32],
}
pub trait Store: Send + Sync {
    fn set_unit(&self, _: &str, _: &UnitChoice) -> Result<()> {
        Err(Error::CapabilityDenied)
    }
    fn companion(&self, root: &Link, key: &str) -> Result<Option<Vec<u8>>>;
    fn record(&self, root: &Link, asset: &Asset, result: &Observation) -> Result<()>;
    fn exchange(&self, asset: &Asset) -> Result<Option<(Facts, Vec<Dependency>)>>;
}
pub trait Inputs {
    fn read(&mut self, base: &str, uri: &str, role: &str) -> Inspect<Option<Vec<u8>>>;
}
pub trait Reader: Send + Sync {
    fn contract(&self, format: Format) -> Option<Contract>;
    fn inspect(
        &self,
        format: Format,
        data: &[u8],
        access: &mut dyn Inputs,
        decoder: &dyn ImageDecoder,
    ) -> Inspect<Report>;
    fn valid(&self, png: &[u8]) -> bool;
}
pub struct Host {
    pub reader: Arc<dyn Reader>,
    pub decoder: Arc<dyn ImageDecoder>,
}

pub fn resolve(base: &str, uri: &str) -> Inspect<String> {
    if uri.is_empty()
        || uri.len() > 4096
        || uri.contains(['\\', ':', '?', '#', '\0'])
        || uri.starts_with('/')
    {
        return Err("blockedReference");
    }
    let mut decoded = Vec::with_capacity(uri.len());
    let mut iter = uri.bytes();
    while let Some(c) = iter.next() {
        if c == b'%' {
            let mut nybble = || {
                iter.next()
                    .and_then(|v| (v as char).to_digit(16))
                    .ok_or("blockedReference")
            };
            let v = (nybble()? * 16 + nybble()?) as u8;
            if matches!(v, b'.' | b'/' | b'\\' | b'%' | b':' | b'?' | b'#') {
                return Err("blockedReference");
            }
            decoded.push(v);
        } else {
            decoded.push(c)
        }
    }
    let text = std::str::from_utf8(&decoded).map_err(|_| "blockedReference")?;
    let mut path: Vec<_> = base.split('/').collect();
    path.pop();
    for word in text.split('/') {
        match word {
            "." => (),
            ".." => {
                path.pop().ok_or("blockedReference")?;
            }
            "" => return Err("blockedReference"),
            _ => {
                if word.ends_with([' ', '.']) || word.chars().any(char::is_control) {
                    return Err("blockedReference");
                }
                path.push(word)
            }
        }
    }
    let key = path.join("/");
    if path.len() > 128
        || key.len() > 4096
        || !key.rsplit_once('.').is_some_and(|(_, ext)| {
            matches!(
                ext.to_ascii_lowercase().as_str(),
                "bin" | "mtl" | "jpg" | "jpeg" | "png" | "tga" | "exr" | "hdr"
            )
        })
    {
        return Err("blockedReference");
    }
    Ok(key)
}

struct Bound<'a> {
    store: &'a dyn Store,
    disk: &'a dyn Access,
    link: &'a Link,
    base: &'a str,
    refs: Vec<Dependency>,
    remaining: usize,
    guards: Vec<Box<dyn Package>>,
}
fn bounded(file: &mut dyn Package, remaining: &mut usize) -> Inspect<Vec<u8>> {
    let size = usize::try_from(file.size()).map_err(|_| "budget")?;
    if size > MAX_FILE || size > *remaining {
        return Err("budget");
    }
    *remaining -= size;
    let mut data = Vec::with_capacity(size);
    while data.len() < size {
        let offset = data.len();
        let count = (size - offset).min(4 * 1024 * 1024);
        let row = file
            .read(offset as u64, count)
            .map_err(|_| "sourceChanged")?;
        if row.len() != count {
            return Err("sourceChanged");
        }
        data.extend_from_slice(&row);
    }
    Ok(data)
}
impl Inputs for Bound<'_> {
    fn read(&mut self, base: &str, uri: &str, role: &str) -> Inspect<Option<Vec<u8>>> {
        if self.remaining == 0 || self.refs.len() >= MAX_DEPENDENCIES || role.len() > 48 {
            return Err("budget");
        }
        let owner = if base.is_empty() {
            self.base
        } else {
            let parent = resolve(self.base, base)?;
            &self
                .refs
                .iter()
                .find(|r| r.path == parent && r.digest.is_some())
                .ok_or("blockedReference")?
                .path
        };
        let path = resolve(owner, uri)?;
        let stamp = self
            .store
            .companion(self.link, &path)
            .map_err(|_| "scopeChanged")?;
        let mut proof = Dependency {
            path: path.clone(),
            role: role.into(),
            stamp: stamp.clone(),
            digest: None,
            bytes: None,
        };
        let Some(stamp) = stamp else {
            self.refs.push(proof);
            return Ok(None);
        };
        let mut file = self
            .disk
            .relative(self.link, &path, &stamp)
            .map_err(|_| "sourceChanged")?;
        let data = bounded(file.as_mut(), &mut self.remaining)?;
        proof.bytes = Some(data.len() as u64);
        proof.digest = Some(
            self.disk
                .digest(&data)
                .map_err(|_| "sourceChanged")?
                .to_vec(),
        );
        self.refs.push(proof);
        self.guards.push(file);
        Ok(Some(data))
    }
}

impl Host {
    pub fn run(
        &self,
        store: &dyn Store,
        disk: &dyn Access,
        link: &Link,
        a: &Asset,
        format: Format,
    ) -> Result<bool> {
        let contract = Contract::BUILTIN.negotiate(
            self.reader
                .contract(format)
                .ok_or(Error::CapabilityDenied)?,
            INSPECT,
        )?;
        let mut host = Bound {
            store,
            disk,
            link,
            base: &a.key,
            refs: vec![],
            remaining: if contract.capabilities & DEPENDENCIES != 0 {
                MAX_BYTES
            } else {
                MAX_FILE
            },
            guards: vec![],
        };
        let mut content = None;
        let mut attempt = || -> Inspect<Report> {
            let mut primary = disk.open(link, a).map_err(|_| "sourceChanged")?;
            let data = bounded(primary.as_mut(), &mut host.remaining)?;
            host.guards.push(primary);
            content = Some(disk.digest(&data).map_err(|_| "sourceChanged")?);
            if contract.capabilities & DEPENDENCIES == 0 {
                host.remaining = 0
            }
            self.reader
                .inspect(format, &data, &mut host, self.decoder.as_ref())
        };
        let mut report = attempt().unwrap_or_else(Report::failed);
        if report.png.as_ref().is_some_and(|v| {
            contract.capabilities & PREVIEW == 0
                || v.len() > 4 * 1024 * 1024
                || !self.reader.valid(v)
        }) || report.facts.parts.len() > 2048
            || report
                .facts
                .parts
                .iter()
                .any(|(r, t)| r.len() > 48 || t.len() > 512)
            || report
                .facts
                .triangles
                .is_some_and(|n| n as usize > MAX_TRIANGLES)
            || report
                .facts
                .axes
                .iter()
                .flatten()
                .any(|n| *n > i32::MAX as u32)
        {
            report = Report::failed("invalidOutput")
        }
        report.facts.format = format.name().into();
        let image = report.png.as_deref().map(|v| disk.digest(v)).transpose()?;
        let mut key = RENDERER.as_bytes().to_vec();
        key.extend(REVISION.to_le_bytes());
        key.extend(a.rev.0.to_le_bytes());
        key.extend(&a.evidence);
        key.extend(content.unwrap_or_default());
        for item in &host.refs {
            key.extend((item.path.len() as u32).to_le_bytes());
            key.extend(item.path.as_bytes());
            key.extend(item.stamp.as_deref().unwrap_or_default());
            key.extend(item.digest.as_deref().unwrap_or_default());
        }
        let cache_key = disk.digest(&key)?;
        store.record(
            link,
            a,
            &Observation {
                report,
                references: host.refs,
                content,
                image,
                cache_key,
            },
        )?;
        Ok(image.is_some())
    }
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn dependency_resolution_is_relative_and_bounded() {
        assert_eq!(
            resolve("base/f.gltf", "../图 A/%20map.jpg").unwrap(),
            "图 A/ map.jpg"
        );
        for url in [
            "//remote/x.png",
            "https://example.com/q.png",
            "d:/test.png",
            "%252e%252e/a.png",
            "x%2fy.png",
            "..%5cfile.png",
            "%2e%2e/out.png",
            "../../a.png",
            "x.jpg:stream",
            "a\0file.png",
            "file.exe",
            "folder./f.png",
        ] {
            assert!(resolve("item/model.obj", url).is_err(), "{url}");
        }
    }
}

#[cfg(test)]
mod replacement {
    use super::*;
    use shijing_domain::{AssetId, Revision, SourceId, library::Origin};
    use std::sync::Mutex;
    struct Sample(u16);
    impl Reader for Sample {
        fn contract(&self, _: Format) -> Option<Contract> {
            Some(Contract {
                major: self.0,
                minor: 0,
                capabilities: INSPECT,
            })
        }
        fn inspect(
            &self,
            format: Format,
            data: &[u8],
            access: &mut dyn Inputs,
            _: &dyn ImageDecoder,
        ) -> Inspect<Report> {
            assert_eq!(format, Format::Glb);
            assert_eq!(data, b"example");
            assert!(access.read("", "sibling.bin", "buffer").is_err());
            Ok(Report {
                facts: Facts {
                    status: "ready".into(),
                    ..Default::default()
                },
                png: None,
                reason: "noPreview",
            })
        }
        fn valid(&self, _: &[u8]) -> bool {
            false
        }
    }
    struct Stub(Mutex<Vec<String>>);
    impl Store for Stub {
        fn companion(&self, _: &Link, _: &str) -> Result<Option<Vec<u8>>> {
            unreachable!()
        }
        fn record(&self, _: &Link, _: &Asset, o: &Observation) -> Result<()> {
            self.0.lock().unwrap().push(o.report.facts.status.clone());
            Ok(())
        }
        fn exchange(&self, _: &Asset) -> Result<Option<(Facts, Vec<Dependency>)>> {
            unreachable!()
        }
    }
    struct Memory;
    impl ImageDecoder for Memory {
        fn pixels(&self, _: &[u8], _: bool) -> Option<crate::media::Pixels> {
            None
        }
    }
    impl Package for Memory {
        fn size(&self) -> u64 {
            7
        }
        fn read(&mut self, _: u64, _: usize) -> Result<Vec<u8>> {
            Ok(b"example".to_vec())
        }
    }
    impl Access for Memory {
        fn open(&self, _: &Link, _: &Asset) -> Result<Box<dyn Package>> {
            Ok(Box::new(Memory))
        }
        fn digest(&self, _: &[u8]) -> Result<[u8; 32]> {
            Ok([0; 32])
        }
    }
    #[test]
    fn inspect_only_adapter_has_no_implicit_io() {
        let store = Stub(Mutex::new(vec![]));
        let link = Link {
            id: SourceId("a".into()),
            origin: Origin {
                chain: vec![1],
                name: "Root".into(),
            },
            root: String::new(),
            layout: String::new(),
            state: "active".into(),
            revision: 2,
            phase: "complete".into(),
        };
        let a = Asset {
            id: AssetId("i".into()),
            source: link.id.clone(),
            key: "a.glb".into(),
            name: "a".into(),
            kind: String::new(),
            form: String::new(),
            components: None,
            variant: None,
            height_mm: None,
            evidence: vec![7],
            rev: Revision(1),
        };
        for major in [2, 1] {
            let host = Host {
                reader: Arc::new(Sample(major)),
                decoder: Arc::new(Memory),
            };
            assert_eq!(
                host.run(&store, &Memory, &link, &a, Format::Glb),
                if major == 1 {
                    Ok(false)
                } else {
                    Err(Error::CapabilityDenied)
                }
            );
        }
        assert_eq!(store.0.lock().unwrap().as_slice(), ["ready"]);
    }
}
