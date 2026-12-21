//! Read just the editor tables. Class and object identity are reconciled separately.
use crate::header::{self, Cursor, Header};
use shijing_application::{media::Package, packages::Parser};
use shijing_domain::{
    catalog::Asset,
    packages::{Metadata, package_path},
};

pub struct Tables;
const MAX: usize = 4 * 1024 * 1024;
fn section(h: &Header, file: &mut dyn Package, start: u64, limit: usize) -> Option<Vec<u8>> {
    if !(h.floor..h.end).contains(&start) {
        return None;
    }
    let end = [
        h.names.1,
        h.imports.1,
        h.exports.1,
        h.depends,
        h.soft.1,
        h.registry,
        h.thumbs,
        h.end,
    ]
    .into_iter()
    .filter(|&x| x > start && x <= h.end)
    .min()?;
    file.read(start, ((end - start) as usize).min(limit)).ok()
}
fn fname(c: &mut Cursor<'_>, names: &[String]) -> Option<String> {
    let name = names.get(c.i32()? as usize)?;
    let n = c.i32()?;
    if n < 0 || name.len() > 1024 {
        return None;
    }
    Some(if n == 0 {
        name.clone()
    } else {
        format!("{name}_{}", n - 1)
    })
}
fn index(c: &mut Cursor<'_>, h: &Header) -> Option<i32> {
    let n = c.i32()?;
    (-(h.imports.0 as i32) <= n && n <= h.exports.0 as i32).then_some(n)
}
fn edge(m: &mut Metadata, s: String, soft: bool) -> Option<()> {
    if s.is_empty() || s == "None" {
        return Some(());
    }
    if !package_path(&s) || m.soft.len() + m.hard.len() > 16384 {
        return None;
    }
    if soft {
        m.soft.insert(s);
    } else {
        m.hard.insert(s);
    }
    Some(())
}
fn decode(h: &Header, a: &Asset, file: &mut dyn Package, m: &mut Metadata) -> Option<()> {
    if h.names.0 == 0 || h.exports.0 == 0 || h.imports.0 > 65536 {
        return None;
    }
    let table = section(h, file, h.names.1, MAX)?;
    let mut c = Cursor::new(&table);
    let mut names = Vec::new();
    for _ in 0..h.names.0 {
        names.push(c.string()?);
        if h.ue4 >= 504 {
            c.take(4)?;
        }
    }
    m.names = names.len() as u32;
    let mut imports = vec![String::new()];
    let mut mesh_packages = Vec::new();
    let mut package_indices = std::collections::BTreeSet::new();
    let mut text_bytes = 0;
    if h.imports.0 > 0 {
        let table = section(h, file, h.imports.1, MAX)?;
        let mut c = Cursor::new(&table);
        for _ in 0..h.imports.0 {
            let module = fname(&mut c, &names)?;
            // FObjectImport.ClassPackage is independent of a top-level Package import.
            // Missing it can hide native dependencies even on a texture.
            if module.starts_with("/Script/") {
                edge(m, module.clone(), false)?;
            }
            let class = fname(&mut c, &names)?;
            let outer = index(&mut c, h)?;
            let name = fname(&mut c, &names)?;
            text_bytes += name.len();
            if text_bytes > MAX {
                return None;
            }
            if class == "Package" && outer == 0 {
                package_indices.insert(imports.len());
                edge(m, name.clone(), false)?;
            }
            let declared = if h.ue4 >= 520 {
                fname(&mut c, &names)?
            } else {
                String::new()
            };
            if class == "StaticMesh" && module == "/Script/Engine" {
                mesh_packages.push((outer, declared.clone()));
            }
            edge(m, declared, false)?;
            if h.ue5 >= 1003 && !matches!(c.i32()?, 0 | 1) {
                return None;
            }
            imports.push(name);
        }
    }
    for (outer, declared) in mesh_packages {
        let name = if outer < 0 && package_indices.contains(&((-outer) as usize)) {
            let resolved = imports.get((-outer) as usize)?;
            if !declared.is_empty() && declared != "None" && declared != *resolved {
                continue;
            }
            resolved
        } else {
            &declared
        };
        if package_path(name) && m.hard.contains(name) {
            m.mesh_refs.insert(name.clone());
        }
    }
    m.imports = h.imports.0 as u32;
    if h.soft.0 > 0 {
        let table = section(h, file, h.soft.1, MAX)?;
        let mut c = Cursor::new(&table);
        for _ in 0..h.soft.0 {
            let name = if h.ue4 >= 514 {
                fname(&mut c, &names)?
            } else {
                c.string()?
            };
            edge(m, name.split('.').next()?.into(), true)?;
        }
    }
    let len = h.depends.checked_sub(h.exports.1)? as usize;
    if len > MAX || !len.is_multiple_of(h.exports.0) {
        return None;
    }
    let stride = len / h.exports.0;
    if !(56..=176).contains(&stride) {
        return None;
    }
    let table = section(h, file, h.exports.1, len)?;
    if table.len() != len {
        return None;
    }
    let mut exports = Vec::new();
    for entry in table.chunks_exact(stride) {
        let mut item = Cursor::new(entry);
        let cls = index(&mut item, h)?;
        index(&mut item, h)?;
        if h.ue4 >= 508 {
            index(&mut item, h)?;
        }
        let outer = index(&mut item, h)?;
        let name = fname(&mut item, &names)?;
        text_bytes += name.len();
        if text_bytes > MAX {
            return None;
        }
        exports.push((cls, outer, name));
    }
    m.exports = exports.len() as u32;
    for (class, outer, name) in &exports {
        let cls = if *class < 0 {
            imports.get((-*class) as usize)?
        } else if *class > 0 {
            &exports.get((*class - 1) as usize)?.2
        } else {
            continue;
        };
        if *outer == 0 && name.eq_ignore_ascii_case(&a.name) {
            if !m.exported.is_empty() {
                return None;
            }
            m.exported = cls.clone();
        }
        if matches!(
            cls.as_str(),
            "StaticMeshComponent"
                | "InstancedStaticMeshComponent"
                | "HierarchicalInstancedStaticMeshComponent"
                | "SplineMeshComponent"
        ) {
            m.components += 1;
        }
        m.scripts |= cls.starts_with("K2Node_") && cls != "K2Node_Event";
    }
    Some(())
}
fn external(a: &Asset) -> bool {
    a.key.split('/').any(|p| {
        p.eq_ignore_ascii_case("__ExternalActors__")
            || p.eq_ignore_ascii_case("__ExternalObjects__")
    })
}
fn registry(h: &Header, a: &Asset, file: &mut dyn Package, m: &mut Metadata) -> Option<()> {
    let table = section(h, file, h.registry, 2 * 1024 * 1024)?;
    let mut c = Cursor::new(&table);
    if h.ue4 >= 521 {
        c.take(8)?;
    }
    m.registrations = c.count(4096)? as u32;
    for _ in 0..m.registrations {
        let name = c.string()?;
        let class = c.string()?;
        let wanted = name.eq_ignore_ascii_case(&a.name) || (external(a) && m.registrations == 1);
        if wanted {
            if !m.registered.is_empty() {
                return None;
            }
            m.registered = class;
        }
        for _ in 0..c.count(32768)? {
            let k = c.string()?;
            let v = c.text(1048576)?;
            if wanted
                && matches!(
                    k.as_str(),
                    "NativeParentClass"
                        | "ParentClass"
                        | "GeneratedClass"
                        | "BlueprintType"
                        | "Triangles"
                        | "Materials"
                        | "LODs"
                        | "ApproxSize"
                        | "NumVertices"
                        | "NaniteEnabled"
                )
                && (v.len() > 8192 || m.tags.insert(k, v).is_some())
            {
                return None;
            }
        }
    }
    Some(())
}
impl Parser for Tables {
    fn parse(&self, a: &Asset, file: &mut dyn Package) -> Metadata {
        let Some(h) = header::read(file) else {
            return Metadata {
                status: "unsupportedHeader".into(),
                ..Default::default()
            };
        };
        let mut m = Metadata {
            engine: h.engine.clone(),
            ue4: h.ue4,
            ue5: h.ue5,
            raw: h.raw.clone(),
            ..Default::default()
        };
        let decoded = decode(&h, a, file, &mut m).is_some();
        let registered = registry(&h, a, file, &mut m).is_some();
        m.status = if !decoded {
            "incompleteTables"
        } else if !registered {
            "incompleteRegistry"
        } else if external(a) {
            "levelOwned"
        } else if m.registered.is_empty() || m.exported.is_empty() {
            "objectMismatch"
        } else if m.registered.rsplit('.').next() != Some(&m.exported) {
            "classConflict"
        } else {
            "matched"
        }
        .into();
        m
    }
}
