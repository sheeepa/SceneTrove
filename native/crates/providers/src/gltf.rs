//! Static triangle scenes. A root representation is one selection even when it has several instances.
use crate::{gltf_data::*, mesh::*};
use serde_json::Value;
use shijing_application::{
    formats::{Inputs, Inspect, Report},
    media::ImageDecoder,
};

fn vector<const N: usize>(v: &Value, key: &str, mut base: [f64; N]) -> Inspect<[f64; N]> {
    if let Some(value) = v.get(key) {
        let entries = value
            .as_array()
            .filter(|vs| vs.len() == N)
            .ok_or("invalidVector")?;
        for (dst, n) in base.iter_mut().zip(entries) {
            *dst = n
                .as_f64()
                .filter(|v| v.is_finite() && v.abs() <= 1e10)
                .ok_or("invalidVector")?;
        }
    }
    Ok(base)
}
fn local(v: &Value) -> Inspect<Matrix> {
    if v.get("matrix").is_some() {
        let m = vector(v, "matrix", ID)?;
        if [m[3], m[7], m[11], m[15]] != [0., 0., 0., 1.]
            || ["translation", "rotation", "scale"]
                .iter()
                .any(|s| v.get(*s).is_some())
        {
            return Err("badTransform");
        }
        return Ok(m);
    }
    let [a, b, c] = vector(v, "translation", [0.; 3])?;
    let [i, j, k] = vector(v, "scale", [1.; 3])?;
    let [x, y, z, w] = vector(v, "rotation", [0., 0., 0., 1.])?;
    let norm = x * x + y * y + z * z + w * w;
    if (norm - 1.).abs() > 1e-4 {
        return Err("badTransform");
    }
    let t = 2. / norm;
    Ok([
        i * (1. - t * (y * y + z * z)),
        i * t * (x * y + z * w),
        i * t * (x * z - y * w),
        0.,
        j * t * (x * y - z * w),
        j * (1. - t * (x * x + z * z)),
        j * t * (y * z + x * w),
        0.,
        k * t * (x * z + y * w),
        k * t * (y * z - x * w),
        k * (1. - t * (x * x + y * y)),
        0.,
        a,
        b,
        c,
        1.,
    ])
}

fn materials(
    input: &Buffers<'_>,
    scene: &mut Scene,
    access: &mut dyn Inputs,
    decoder: &dyn ImageDecoder,
) -> Inspect<()> {
    let v = input.doc;
    let images = list(v, "images")?;
    if images.len() > 128 {
        return Err("budget");
    }
    let mut roles = vec!["image"; images.len()];
    let mut indices = vec![];
    for (i, m) in list(v, "materials")?.iter().enumerate() {
        scene.label(
            "material",
            m["name"].as_str().unwrap_or(&format!("#{}", i + 1)),
        )?;
        let pbr = &m["pbrMetallicRoughness"];
        let rgb = vector(pbr, "baseColorFactor", [1.; 4])?;
        if rgb.iter().any(|n| !(0.0..=1.0).contains(n)) {
            return Err("badMaterial");
        }
        let mut diffuse = None;
        for (role, o) in [
            ("metalRough", &pbr["metallicRoughnessTexture"]),
            ("normal", &m["normalTexture"]),
            ("occlusion", &m["occlusionTexture"]),
            ("emissive", &m["emissiveTexture"]),
            ("baseColor", &pbr["baseColorTexture"]),
        ] {
            if o.is_null() {
                continue;
            }
            let tex = at(list(v, "textures")?, &o["index"])?;
            let slot = index(&tex["source"])?;
            let Some(entry) = roles.get_mut(slot) else {
                return Err("badIndex");
            };
            if *entry != "baseColor" {
                *entry = role
            }
            scene.label(role, &format!("{} → {}", i + 1, slot + 1))?;
            if role == "baseColor" {
                if get(o, "texCoord", 0)? == 0 && o.get("extensions").is_none() {
                    diffuse = Some(slot)
                } else {
                    scene.simplified = true;
                }
            }
        }
        let to_srgb = |x: f64| (x.powf(1. / 2.2) * 255.).round() as u8;
        scene.materials.push(Material {
            rgb: [to_srgb(rgb[0]), to_srgb(rgb[1]), to_srgb(rgb[2])],
            image: None,
        });
        indices.push(diffuse);
        if rgb[3] < 1. || m.get("alphaMode").is_some_and(|mode| mode != "OPAQUE") {
            scene.simplified = true
        }
    }
    let mut loaded = vec![];
    let mut budget = 96 * 1024 * 1024usize;
    for (item, role) in images.iter().zip(roles) {
        let bytes = match (item.get("uri"), item.get("bufferView")) {
            (Some(Value::String(uri)), None) if uri.starts_with("data:") => {
                Some(embedded(uri, true)?)
            }
            (Some(Value::String(uri)), None) => access.read("", uri, role)?,
            (None, Some(n))
                if matches!(item["mimeType"].as_str(), Some("image/jpeg" | "image/png")) =>
            {
                let b = input.bytes(at(list(v, "bufferViews")?, n)?)?;
                if b.len() > budget {
                    return Err("budget");
                }
                Some(b.to_vec())
            }
            _ => return Err("badImage"),
        };
        let mut decoded = None;
        if let Some(bytes) = bytes {
            budget = budget.checked_sub(bytes.len()).ok_or("budget")?;
            let signature =
                bytes.starts_with(b"\x89PNG\r\n\x1a\n") || bytes.starts_with(&[255, 216, 255]);
            if !signature {
                scene.facts.status = "badImage".into()
            }
            if role == "baseColor" {
                decoded = scene.texture(&bytes, decoder);
                if decoded.is_none() {
                    scene.simplified = true;
                    scene.facts.status = "badImage".into()
                }
            }
        } else {
            scene.simplified = true;
            scene.facts.status = "missingTexture".into()
        }
        loaded.push(decoded);
    }
    for (m, index) in scene.materials.iter_mut().zip(indices) {
        m.image = index.and_then(|n| loaded[n])
    }
    Ok(())
}
fn primitive(input: &Buffers<'_>, p: &Value, m: &Matrix, scene: &mut Scene) -> Inspect<()> {
    if get(p, "mode", 4)? != 4 || p.get("targets").is_some() {
        return Err("notStaticTriangles");
    }
    let attrs = &p["attributes"];
    let positions = input.elements(&attrs["POSITION"], "VEC3")?;
    let tex = attrs
        .get("TEXCOORD_0")
        .map(|v| input.elements(v, "VEC2"))
        .transpose()?;
    let normals = attrs
        .get("NORMAL")
        .map(|v| input.elements(v, "VEC3"))
        .transpose()?;
    if tex.as_ref().is_some_and(|t| t.count != positions.count)
        || normals.as_ref().is_some_and(|t| t.count != positions.count)
    {
        return Err("badAccessor");
    }
    let indices = p
        .get("indices")
        .map(|i| input.elements(i, "SCALAR"))
        .transpose()?;
    let material = p.get("material").map(index).transpose()?;
    if tex.is_none()
        && material
            .and_then(|i| scene.materials.get(i))
            .and_then(|m| m.image)
            .is_some()
    {
        return Err("badAccessor");
    }
    let count = indices.as_ref().map_or(positions.count, |t| t.count);
    if !count.is_multiple_of(3) {
        return Err("badIndex");
    }
    for first in (0..count).step_by(3) {
        let mut points = [[0.; 3]; 3];
        let mut uv = [[0.; 2]; 3];
        for n in 0..3 {
            let i = match &indices {
                Some(t) => t.number(first + n, 0)? as usize,
                None => first + n,
            };
            let [x, y, z] = point(
                m,
                [
                    positions.number(i, 0)?,
                    positions.number(i, 1)?,
                    positions.number(i, 2)?,
                ],
            );
            points[n] = [x, -z, y];
            if let Some(ref t) = tex {
                uv[n] = t.uv(i)?
            }
            if let Some(ref t) = normals {
                for k in 0..3 {
                    t.number(i, k)?;
                }
            }
        }
        scene.add(points, uv, material)?;
    }
    Ok(())
}
fn traverse(input: &Buffers<'_>, scene: &mut Scene) -> Inspect<()> {
    let doc = input.doc;
    let nodes = list(doc, "nodes")?;
    let scenes = list(doc, "scenes")?;
    let mut parents = vec![false; nodes.len()];
    for n in nodes {
        for child in list(n, "children")? {
            let flag = parents.get_mut(index(child)?).ok_or("badIndex")?;
            if *flag {
                return Err("invalidHierarchy");
            }
            *flag = true;
        }
    }
    let mut roots = vec![];
    if scenes.is_empty() && doc.get("scene").is_none() {
        roots.extend((0..nodes.len()).filter(|i| !parents[*i]));
    } else {
        let which = get(doc, "scene", 0)?;
        let active = scenes.get(which).ok_or("badScene")?;
        scene.label(
            "scene",
            active["name"]
                .as_str()
                .unwrap_or(&format!("#{}", which + 1)),
        )?;
        for v in list(active, "nodes")? {
            let n = index(v)?;
            if n >= nodes.len() || parents[n] {
                return Err("invalidHierarchy");
            }
            roots.push(n);
        }
    }
    if doc.get("scene").is_none() && scene.facts.status == "ready" {
        scene.facts.status = "implicitScene".into()
    }
    if roots.is_empty() && !nodes.is_empty() {
        return Err("invalidHierarchy");
    }
    let mut seen = vec![false; nodes.len()];
    let mut todo = roots
        .into_iter()
        .rev()
        .map(|n| (n, ID, 0))
        .collect::<Vec<_>>();
    let mut instances = 0u32;
    while let Some((index, parent, level)) = todo.pop() {
        if level > 96 || seen[index] {
            return Err("invalidHierarchy");
        }
        seen[index] = true;
        let node = &nodes[index];
        if node.get("skin").is_some() || node.get("weights").is_some() {
            return Err("animated");
        }
        let world = compose(parent, local(node)?);
        if let Some(n) = node.get("mesh") {
            let mesh = at(list(doc, "meshes")?, n)?;
            instances += 1;
            scene.label(
                "node",
                node["name"]
                    .as_str()
                    .or_else(|| mesh["name"].as_str())
                    .unwrap_or(&format!("#{}", index + 1)),
            )?;
            for item in list(mesh, "primitives")? {
                primitive(input, item, &world, scene)?
            }
        }
        for child in list(node, "children")?.iter().rev() {
            todo.push((crate::gltf_data::index(child)?, world, level + 1))
        }
    }
    if scenes.is_empty() && seen.contains(&false) {
        return Err("invalidHierarchy");
    }
    scene.facts.instances = Some(instances);
    Ok(())
}
pub fn inspect(
    bytes: &[u8],
    glb: bool,
    access: &mut dyn Inputs,
    decoder: &dyn ImageDecoder,
) -> Inspect<Report> {
    let (doc, bin) = document(bytes, glb)?;
    let input = Buffers::load(&doc, bin, access)?;
    let mut scene = Scene::new("2.0", "m", "Y+ → Z+");
    materials(&input, &mut scene, access, decoder)?;
    traverse(&input, &mut scene)?;
    scene.finish(Some(1000.))
}
