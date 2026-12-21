//! OBJ and MTL are read only as data. Never run a command or resolve a path outside this source.
use crate::{mesh::*, polygons::polygon};
use shijing_application::{
    formats::{Inputs, Inspect, Report},
    media::ImageDecoder,
};
use std::collections::BTreeMap;
fn number(s: &str) -> Inspect<f64> {
    s.parse::<f64>()
        .ok()
        .filter(|v| v.is_finite() && v.abs() <= 1e10)
        .ok_or("invalidGeometry")
}
fn xyz(rest: &str) -> Inspect<V3> {
    let mut it = rest.split_ascii_whitespace();
    let mut next = || number(it.next().ok_or("invalidGeometry")?);
    Ok([next()?, next()?, next()?])
}
fn slot(code: &str, n: usize) -> Inspect<usize> {
    let k = code.parse::<i32>().map_err(|_| "badIndex")? as i64;
    let h = if k < 0 { n as i64 + k } else { k - 1 };
    if h < 0 || h >= n as i64 {
        Err("badIndex")
    } else {
        Ok(h as usize)
    }
}
fn lines(raw: &[u8]) -> Inspect<impl Iterator<Item = Inspect<(&str, &str)>>> {
    let text = std::str::from_utf8(raw.strip_prefix(&[239, 187, 191]).unwrap_or(raw))
        .map_err(|_| "textEncoding")?;
    if text.contains('\0') {
        return Err("textEncoding");
    }
    Ok(text.lines().filter_map(|line| {
        let trimmed = line.split('#').next()?.trim();
        if trimmed.is_empty() {
            return None;
        }
        if trimmed.len() > 65536 {
            return Some(Err("budget"));
        }
        let (name, args) = trimmed
            .split_once(char::is_whitespace)
            .unwrap_or((trimmed, ""));
        Some(Ok((name, args.trim())))
    }))
}
pub(super) fn map_name(mut s: &str) -> Option<&str> {
    while s.starts_with('-') {
        let (key, tail) = s.split_once(char::is_whitespace)?;
        s = tail.trim_start();
        let n = match key {
            "-bm" | "-clamp" | "-imfchan" | "-blendu" | "-blendv" | "-type" | "-texres"
            | "-boost" => 1,
            "-mm" => 2,
            "-o" | "-s" | "-t" => 3,
            _ => return None,
        };
        for i in 0..n {
            let (arg, tail) = s.split_once(char::is_whitespace).unwrap_or((s, ""));
            if n == 3 && i > 0 && number(arg).is_err() {
                break;
            }
            s = tail.trim_start()
        }
    }
    (!s.is_empty()).then(|| s.trim_matches('"'))
}
fn add_slot(scene: &mut Scene, slots: &mut BTreeMap<String, usize>, name: &str) -> Inspect<usize> {
    if name.is_empty() || name.len() > 512 {
        return Err("badMaterial");
    }
    if let Some(i) = slots.get(name) {
        return Ok(*i);
    }
    let slot = scene.materials.len();
    scene.label("material", name)?;
    scene.materials.push(Material {
        rgb: [205, 198, 185],
        image: None,
    });
    slots.insert(name.into(), slot);
    Ok(slot)
}
fn mtl(
    path: &str,
    scene: &mut Scene,
    slots: &mut BTreeMap<String, usize>,
    io: &mut dyn Inputs,
    decoder: &dyn ImageDecoder,
) -> Inspect<()> {
    let Some(data) = io.read("", path, "material")? else {
        scene.facts.status = "missingMaterial".into();
        return Ok(());
    };
    let mut current = None;
    for row in lines(&data)? {
        let (cmd, args) = row?;
        if cmd == "newmtl" {
            current = Some(add_slot(scene, slots, args)?);
            continue;
        }
        let Some(i) = current else { continue };
        if cmd == "Kd" {
            scene.materials[i].rgb =
                xyz(args)?.map(|n| (n.clamp(0., 1.).powf(1. / 2.2) * 255.).round() as u8);
            continue;
        }
        let usage = match cmd {
            "map_Kd" => "baseColor",
            "map_Ks" => "specular",
            "map_Ka" => "occlusion",
            "map_Pr" => "roughness",
            "map_Pm" => "metallic",
            "map_Ke" => "emissive",
            "map_D" | "map_d" => "opacity",
            "bump" | "map_bump" | "map_Bump" | "norm" => "normal",
            "disp" => "height",
            _ => continue,
        };
        scene.label(usage, &format!("{} → {}", i + 1, usage))?;
        let Some(uri) = map_name(args) else {
            scene.simplified = true;
            continue;
        };
        let bytes = match io.read(path, &uri.replace('\\', "/"), usage) {
            Ok(Some(b)) => b,
            Ok(None) => {
                scene.facts.status = "missingTexture".into();
                continue;
            }
            Err("blockedReference") => {
                scene.facts.status = "blockedReference".into();
                continue;
            }
            Err(reason) => return Err(reason),
        };
        if usage == "baseColor" {
            let image = scene.texture(&bytes, decoder);
            if image.is_none() {
                scene.facts.status = "badImage".into();
                scene.simplified = true;
            }
            scene.materials[i].image = image;
            if image.is_some() {
                scene.materials[i].rgb = [255; 3]
            }
        }
    }
    Ok(())
}
pub fn inspect(data: &[u8], io: &mut dyn Inputs, decoder: &dyn ImageDecoder) -> Inspect<Report> {
    let mut scene = Scene::new("", "", "Y+ → Z+");
    let mut coords = vec![];
    let mut uv: Vec<Uv> = vec![];
    let mut normals = 0;
    let mut groups = 0;
    let mut selected = None;
    let mut slots = BTreeMap::new();
    let mut remaining = 16_000_000;
    for row in lines(data)? {
        let (cmd, args) = row?;
        if coords.len() + uv.len() + normals > 3_000_000 {
            return Err("budget");
        }
        match cmd {
            "v" => {
                let [x, y, z] = xyz(args)?;
                coords.push([x, -z, y])
            }
            "vt" => {
                let mut p = args.split_ascii_whitespace();
                let u = number(p.next().ok_or("invalidGeometry")?)?;
                let v = number(p.next().unwrap_or("0"))?;
                uv.push([u, 1. - v]);
            }
            "vn" => {
                xyz(args)?;
                normals += 1
            }
            "o" => {
                scene.label("object", args)?;
                groups += 1
            }
            "g" => scene.label("group", args)?,
            "mtllib" => {
                let libraries = args.split_ascii_whitespace().collect::<Vec<_>>();
                let libraries = if libraries
                    .iter()
                    .all(|s| s.to_ascii_lowercase().ends_with(".mtl"))
                {
                    libraries
                } else {
                    vec![args]
                };
                for path in libraries {
                    if let Err(why) = mtl(
                        &path.trim_matches('"').replace('\\', "/"),
                        &mut scene,
                        &mut slots,
                        io,
                        decoder,
                    ) {
                        if matches!(why, "blockedReference" | "badMaterial" | "textEncoding") {
                            scene.facts.status = why.into();
                            scene.simplified = true;
                        } else {
                            return Err(why);
                        }
                    }
                }
            }
            "usemtl" => {
                if !slots.contains_key(args) && scene.facts.status == "ready" {
                    scene.facts.status = "missingMaterial".into()
                }
                selected = Some(add_slot(&mut scene, &mut slots, args)?);
            }
            "f" => {
                let mut positions = Vec::with_capacity(4);
                let mut tex = Vec::with_capacity(4);
                let mut valid_uv = true;
                for item in args.split_ascii_whitespace() {
                    if positions.len() >= 256 {
                        return Err("unsupportedPolygon");
                    }
                    let mut parts = item.split('/');
                    positions.push(coords[slot(parts.next().ok_or("badIndex")?, coords.len())?]);
                    if let Some(s) = parts.next().filter(|s| !s.is_empty()) {
                        tex.push(uv[slot(s, uv.len())?])
                    } else {
                        valid_uv = false;
                        tex.push([0.; 2])
                    }
                    if let Some(s) = parts.next().filter(|s| !s.is_empty()) {
                        slot(s, normals)?;
                    }
                    if parts.next().is_some() {
                        return Err("badIndex");
                    }
                }
                let mut material = selected;
                if !valid_uv && material.is_some_and(|i| scene.materials[i].image.is_some()) {
                    material = None;
                    scene.simplified = true
                }
                polygon(&mut scene, &positions, &tex, material, &mut remaining)?;
            }
            "l" | "p" | "curv" | "surf" | "call" | "csh" => return Err("unsupportedGeometry"),
            _ => (),
        }
    }
    scene.facts.instances = Some(groups.max(1));
    scene.finish(None)
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn negative_indices_are_local() {
        assert_eq!(slot("-1", 4), Ok(3));
        assert_eq!(slot("-4", 4), Ok(0));
        for s in ["0", "-5", "5", "-2147483648", "18446744073709551616"] {
            assert!(slot(s, 4).is_err())
        }
        assert_eq!(
            map_name("-bm 0.40 bumps with spaces.jpg"),
            Some("bumps with spaces.jpg")
        );
    }
}
