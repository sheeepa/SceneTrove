//! Data-only static mesh adapter for a bounded subset of FBX 7.x.
use crate::{
    fbx_data::{Node, parse},
    fbx_transform::{self, Space},
    mesh::*,
    polygons::polygon,
};
use shijing_application::{
    formats::{Inputs, Inspect, Report},
    media::ImageDecoder,
};
use std::collections::{HashMap, HashSet};
const BAD: &str = "badFbx";
fn vertex_index(n: i32) -> Inspect<usize> {
    n.try_into().map_err(|_| "badIndex")
}
struct Layer<'a> {
    mode: &'a str,
    items: &'a [f64],
    ids: Option<&'a [i32]>,
}
impl<'a> Layer<'a> {
    fn read(node: &'a Node, name: &str) -> Inspect<Self> {
        let mode = node.named("MappingInformationType")?.label()?;
        let refs = node.named("ReferenceInformationType")?.label()?;
        let items = node.named(name)?.numbers()?;
        let ids = match refs {
            "Direct" => None,
            "Index" | "IndexToDirect" => Some(node.named(&format!("{name}Index"))?.ints()?),
            _ => return Err("unsupportedLayer"),
        };
        Ok(Self { mode, items, ids })
    }
    fn get<const N: usize>(&self, idx: usize, point: usize, face: usize) -> Inspect<[f64; N]> {
        let k = match self.mode {
            "ByPolygonVertex" => idx,
            "ByVertice" | "ByVertex" => point,
            "ByPolygon" => face,
            "AllSame" => 0,
            _ => return Err("unsupportedLayer"),
        };
        let ordinal = if let Some(ids) = self.ids {
            vertex_index(*ids.get(k).ok_or("badIndex")?)?
        } else {
            k
        };
        let values: [f64; N] = self
            .items
            .get(ordinal * N..ordinal * N + N)
            .ok_or("badIndex")?
            .try_into()
            .map_err(|_| BAD)?;
        if !values.iter().all(|v| v.is_finite()) {
            return Err("invalidGeometry");
        }
        Ok(values)
    }
}
fn geometry(
    scene: &mut Scene,
    geo: &Node,
    transform: Matrix,
    space: Space,
    mats: &[usize],
    budget: &mut usize,
) -> Inspect<()> {
    let vertices = geo.named("Vertices")?.numbers()?;
    if !vertices.len().is_multiple_of(3) || vertices.is_empty() {
        return Err("invalidGeometry");
    }
    let indices = geo.named("PolygonVertexIndex")?.ints()?;
    let uv = geo
        .child("LayerElementUV")
        .map(|n| Layer::read(n, "UV"))
        .transpose()?;
    let normals = geo
        .child("LayerElementNormal")
        .map(|n| Layer::read(n, "Normals"))
        .transpose()?;
    let materials = geo
        .child("LayerElementMaterial")
        .map(|n| -> Inspect<_> {
            Ok((
                n.named("MappingInformationType")?.label()?,
                n.named("Materials")?.ints()?,
            ))
        })
        .transpose()?;
    let mut pts = Vec::with_capacity(4);
    let mut coords = Vec::with_capacity(4);
    let mut face = 0;
    for (at, &index) in indices.iter().enumerate() {
        if pts.len() >= 256 {
            return Err("unsupportedPolygon");
        }
        let i = vertex_index(if index < 0 { !index } else { index })?;
        let p = vertices
            .get(3 * i..3 * i + 3)
            .ok_or("badIndex")?
            .try_into()
            .map_err(|_| BAD)?;
        pts.push(space.convert(point(&transform, p)));
        if let Some(n) = &normals {
            n.get::<3>(at, i, face)?;
        }
        coords.push(if let Some(t) = &uv {
            let [u, v] = t.get(at, i, face)?;
            [u, 1. - v]
        } else {
            [0., 0.]
        });
        if index < 0 {
            let mut material = if let Some((mode, items)) = materials {
                let entry = match mode {
                    "AllSame" => 0,
                    "ByPolygon" => face,
                    _ => return Err("unsupportedLayer"),
                };
                let key = *items.get(entry).ok_or("badMaterial")?;
                if key == -1 || mats.is_empty() {
                    None
                } else {
                    Some(*mats.get(vertex_index(key)?).ok_or("badMaterial")?)
                }
            } else {
                mats.first().copied()
            };
            if uv.is_none() && material.is_some_and(|m| scene.materials[m].image.is_some()) {
                material = None;
                scene.simplified = true
            }
            polygon(scene, &pts, &coords, material, budget)?;
            face += 1;
            pts.clear();
            coords.clear();
        }
    }
    if !pts.is_empty() || face == 0 {
        return Err("invalidPolygon");
    }
    Ok(())
}

struct Network<'a> {
    items: HashMap<i64, &'a Node>,
    members: HashMap<i64, Vec<(i64, &'a str)>>,
    parents: HashMap<i64, i64>,
    models: Vec<i64>,
}
impl<'a> Network<'a> {
    fn new(root: &'a Node) -> Inspect<Self> {
        let mut items = HashMap::new();
        let mut members = HashMap::new();
        let mut models = vec![];
        let mut parents = HashMap::new();
        for node in &root.named("Objects")?.children {
            match node.tag.as_str() {
                "AnimationCurve" | "AnimationCurveNode" | "AnimationStack" | "Deformer" => {
                    return Err("animated");
                }
                "Model" | "Geometry" | "Material" | "Texture" | "Video" => (),
                _ => continue,
            }
            let id = node.at(0)?.id()?;
            if id == 0 || items.insert(id, node).is_some() {
                return Err(BAD);
            }
            if node.tag == "Model" {
                if node.at(2)?.text()? == "LimbNode" {
                    return Err("animated");
                }
                models.push(id);
            }
            if node.tag == "Geometry" && node.at(2)?.text()? != "Mesh" {
                return Err("unsupportedGeometry");
            }
        }
        if items.len() > 16384 || models.len() > 2048 {
            return Err("budget");
        }
        for edge in &root.named("Connections")?.children {
            if edge.tag != "C" || !matches!(edge.label()?, "OO" | "OP") {
                continue;
            }
            let from = edge.at(1)?.id()?;
            let to = edge.at(2)?.id()?;
            let Some(item) = items.get(&from) else {
                continue;
            };
            if item.tag == "Model" && edge.label()? == "OO" && parents.insert(from, to).is_some() {
                return Err("invalidHierarchy");
            }
            let role = if edge.label()? == "OP" {
                edge.at(3)?.text()?
            } else {
                ""
            };
            members
                .entry(to)
                .or_insert_with(Vec::new)
                .push((from, role));
        }
        Ok(Self {
            items,
            members,
            models,
            parents,
        })
    }
    fn attached(&self, key: i64) -> &[(i64, &'a str)] {
        self.members
            .get(&key)
            .map(Vec::as_slice)
            .unwrap_or_default()
    }
    fn placement(
        &self,
        key: i64,
        cache: &mut HashMap<i64, (Matrix, Matrix)>,
        level: u8,
    ) -> Inspect<(Matrix, Matrix)> {
        if level > 64 {
            return Err("invalidHierarchy");
        }
        if let Some(m) = cache.get(&key) {
            return Ok(*m);
        }
        let node = self
            .items
            .get(&key)
            .filter(|n| n.tag == "Model")
            .ok_or("invalidHierarchy")?;
        let parent = match self.parents.get(&key) {
            None | Some(0) => ID,
            Some(id) => self.placement(*id, cache, level + 1)?.0,
        };
        let m = fbx_transform::model(node, parent)?;
        cache.insert(key, m);
        Ok(m)
    }
    fn material(
        &self,
        key: i64,
        scene: &mut Scene,
        io: &mut dyn Inputs,
        decoder: &dyn ImageDecoder,
    ) -> Inspect<usize> {
        let m = self.items[&key];
        let mut rgb = fbx_transform::triple(m, "DiffuseColor", 0.75)?
            .map(|n| (n.clamp(0., 1.).powf(1. / 2.2) * 255.) as u8);
        let mut image = None;
        scene.label(
            "material",
            m.at(1)?.text()?.trim_start_matches("Material::"),
        )?;
        for &(texture, role) in self.attached(key) {
            let t = self.items[&texture];
            if t.tag != "Texture" {
                continue;
            }
            let usage = match role {
                "DiffuseColor" | "Diffuse" => "baseColor",
                "NormalMap" | "Bump" => "normal",
                "ReflectionFactor" => "metallic",
                "Shininess" | "Roughness" => "roughness",
                _ => "image",
            };
            scene.label(usage, &format!("{} → {}", scene.materials.len() + 1, usage))?;
            let media = self
                .attached(texture)
                .iter()
                .map(|(id, _)| self.items[id])
                .find(|n| n.tag == "Video");
            if media.is_some_and(|n| n.child("Content").is_some()) {
                scene.facts.status = "embeddedMedia".into();
                continue;
            }
            let relative = |n: &'a Node| {
                n.child("RelativeFilename")
                    .or_else(|| n.child("RelativeFileName"))
            };
            let Some(path) = relative(t).or_else(|| media.and_then(relative)) else {
                scene.facts.status = "blockedReference".into();
                scene.simplified = true;
                continue;
            };
            let uri = path.label()?.replace('\\', "/");
            match io.read("", &uri, usage) {
                Ok(Some(data)) if usage == "baseColor" => {
                    image = scene.texture(&data, decoder);
                    if image.is_some() {
                        rgb = [255; 3]
                    } else {
                        scene.facts.status = "badImage".into();
                    }
                }
                Ok(Some(_)) => (),
                Ok(None) => scene.facts.status = "missingTexture".into(),
                Err("blockedReference") => scene.facts.status = "blockedReference".into(),
                Err(e) => return Err(e),
            }
        }
        let idx = scene.materials.len();
        scene.materials.push(Material { rgb, image });
        Ok(idx)
    }
}

pub fn inspect(data: &[u8], io: &mut dyn Inputs, decoder: &dyn ImageDecoder) -> Inspect<Report> {
    let (root, version) = parse(data)?;
    if let Some(header) = root.child("FBXHeaderExtension")
        && let Some(v) = header.child("FBXVersion")
        && !version.starts_with(&format!("{} ", v.at(0)?.id()?))
    {
        return Err(BAD);
    }
    let space = Space::settings(root.named("GlobalSettings")?)?;
    let unit = space.mm.map_or_else(String::new, |m| format!("{m} mm/u"));
    let mut scene = Scene::new(&version, &unit, &space.label());
    let network = Network::new(&root)?;
    let mut cache = HashMap::new();
    let mut slots = HashMap::new();
    let mut budget = 16_000_000;
    let mut visited = HashSet::new();
    let mut instances = 0;
    for &id in &network.models {
        let (_, m) = network.placement(id, &mut cache, 0)?;
        let mut materials = vec![];
        for &(k, _) in network.attached(id) {
            if network.items[&k].tag == "Material" {
                let idx = if let Some(&i) = slots.get(&k) {
                    i
                } else {
                    let index = network.material(k, &mut scene, io, decoder)?;
                    slots.insert(k, index);
                    index
                };
                materials.push(idx)
            }
        }
        for &(k, _) in network.attached(id) {
            if network.items[&k].tag == "Geometry" {
                let name = network.items[&id]
                    .at(1)?
                    .text()?
                    .trim_start_matches("Model::");
                scene.label("node", name)?;
                geometry(
                    &mut scene,
                    network.items[&k],
                    m,
                    space,
                    &materials,
                    &mut budget,
                )?;
                visited.insert(k);
                instances += 1;
            }
        }
    }
    if visited.len()
        != network
            .items
            .values()
            .filter(|n| n.tag == "Geometry")
            .count()
    {
        return Err("invalidHierarchy");
    }
    scene.facts.instances = Some(instances);
    scene.finish(space.mm)
}
