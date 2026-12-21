//! Deterministic orthographic still. Double-sided triangles, depth buffer, base color and directional light.
use crate::mesh::*;
const SIDE: usize = 384;
const N: usize = SIDE * 2;
fn channel(scene: &Scene, face: &Face, weights: V3, light: f64) -> [u8; 3] {
    let mat = face.material.and_then(|i| scene.materials.get(i));
    let base = mat.map_or([192, 181, 161], |m| m.rgb);
    let tex = mat.and_then(|m| m.image).and_then(|i| scene.images.get(i));
    let sample = if let Some(p) = tex {
        let index = |coord: usize, n: u32| {
            let r = (0..3)
                .map(|i| face.uv[i][coord] * weights[i])
                .sum::<f64>()
                .rem_euclid(1.);
            ((n as f64 * r) as usize).min(n as usize - 1)
        };
        p.rgb[index(1, p.height) * p.width as usize + index(0, p.width)]
    } else {
        [255; 3]
    };
    std::array::from_fn(|i| {
        (base[i] as f64 * sample[i] as f64 * light / 255.)
            .round()
            .clamp(0., 255.) as u8
    })
}
pub fn still(scene: &Scene) -> Option<Vec<u8>> {
    render(scene, [0.59, -1., 0.54])
}
pub fn render(scene: &Scene, angle: V3) -> Option<Vec<u8>> {
    let view = normalize(angle);
    let right = normalize(cross([0., 0., 1.], view));
    let up = cross(view, right);
    let basis = [right, up, view];
    let center = std::array::from_fn(|k| (scene.low[k] + scene.high[k]) * 0.5);
    let project = |p| basis.map(|axis| dot(sub(p, center), axis));
    let mut lo = [f64::INFINITY; 2];
    let mut hi = [f64::NEG_INFINITY; 2];
    for f in &scene.faces {
        for p in f.points.map(project) {
            for k in 0..2 {
                lo[k] = lo[k].min(p[k]);
                hi[k] = hi[k].max(p[k]);
            }
        }
    }
    let side = (hi[0] - lo[0]).max(hi[1] - lo[1]);
    if side < 1e-11 {
        return None;
    }
    let mid = N as f64 * 0.5;
    let scale = N as f64 * 0.86 / side;
    let mut buffer = vec![[0u8; 3]; N * N];
    let mut depths = vec![f64::NEG_INFINITY; N * N];
    let light = normalize([-0.25, -0.52, 0.87]);
    let mut touched = 0;
    let mut budget = 96_000_000usize;
    let edge =
        |a: V3, b: V3, x: f64, y: f64| (b[0] - a[0]) * (y - a[1]) - (b[1] - a[1]) * (x - a[0]);
    for f in &scene.faces {
        let ps = f.points.map(|point| {
            let [x, y, z] = project(point);
            [
                mid + (x - (lo[0] + hi[0]) * 0.5) * scale,
                mid - (y - (lo[1] + hi[1]) * 0.5) * scale,
                z,
            ]
        });
        let [a, b, c] = ps;
        let area = edge(a, b, c[0], c[1]);
        if area.abs() < 1e-7 {
            continue;
        }
        let extent = |k: usize| {
            let lo = ps
                .iter()
                .map(|p| p[k])
                .fold(f64::INFINITY, f64::min)
                .floor()
                .max(0.) as usize;
            let hi = ps
                .iter()
                .map(|p| p[k])
                .fold(f64::NEG_INFINITY, f64::max)
                .ceil()
                .min(N as f64) as usize;
            lo..hi
        };
        let (xs, ys) = (extent(0), extent(1));
        budget = budget.checked_sub(xs.len() * ys.len())?;
        let [aa, bb, cc] = f.points;
        let mut normal = normalize(cross(sub(bb, aa), sub(cc, aa)));
        if dot(normal, view) < 0. {
            normal = normal.map(|n| -n)
        }
        let intensity = 0.66 + 0.46 * dot(normal, light).max(0.) + 0.06 * normal[2];
        for y in ys {
            for x in xs.clone() {
                let (px, py) = (x as f64 + 0.5, y as f64 + 0.5);
                let i = edge(b, c, px, py) / area;
                let j = edge(c, a, px, py) / area;
                let k = 1. - i - j;
                if i.min(j).min(k) < -1e-9 {
                    continue;
                }
                let at = y * N + x;
                let z = i * a[2] + j * b[2] + k * c[2];
                if z <= depths[at] {
                    continue;
                }
                depths[at] = z;
                buffer[at] = channel(scene, f, [i, j, k], intensity);
                touched += 1;
            }
        }
    }
    if touched < 4 {
        return None;
    }
    let mut rgb = Vec::with_capacity(SIDE * SIDE);
    let ground = mid + (hi[1] - lo[1]) * 0.5 * scale;
    for y in (0..N).step_by(2) {
        for x in (0..N).step_by(2) {
            let d = ((x as f64 - mid) / (0.35 * N as f64)).powi(2)
                + ((y as f64 - ground) / (0.055 * N as f64)).powi(2);
            let v = (241. - 10. * (y as f64 / N as f64) - 36. * (-d).exp()) as u8;
            let paper = [v, v - 2, v - 6];
            let offset = y * N + x;
            let quad = [offset, offset + 1, offset + N, offset + N + 1].map(|i| {
                if depths[i].is_finite() {
                    buffer[i]
                } else {
                    paper
                }
            });
            rgb.push(std::array::from_fn(|k| {
                (quad.iter().map(|c| c[k] as u16).sum::<u16>() / 4) as u8
            }));
        }
    }
    crate::png::encode(SIDE as u32, SIDE as u32, &rgb)
}
