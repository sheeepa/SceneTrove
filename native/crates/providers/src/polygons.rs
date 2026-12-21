//! Projection on a dominant axis, simple-polygon checks, then bounded ear clipping.
use crate::mesh::{Scene, Uv, V3};
use shijing_application::formats::Inspect;

fn area(a: Uv, b: Uv, c: Uv) -> f64 {
    (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])
}
fn triangulate(points: &[V3], budget: &mut usize) -> Inspect<Vec<[usize; 3]>> {
    let n = points.len();
    if !(3..=256).contains(&n) {
        return Err("unsupportedPolygon");
    }
    if n == 3 {
        return Ok(vec![[0, 1, 2]]);
    }
    let mut normal = [0f64; 3];
    for i in 0..n {
        let a = points[i];
        let b = points[(i + 1) % n];
        for (k, v) in normal.iter_mut().enumerate() {
            *v += (a[k] - b[k]) * (a[(k + 1) % 3] + b[(k + 1) % 3]);
        }
    }
    let axis = (0..3)
        .max_by(|&a, &b| normal[a].abs().total_cmp(&normal[b].abs()))
        .ok_or("invalidGeometry")?;
    let flat = points
        .iter()
        .map(|p| [p[axis], p[(axis + 1) % 3]])
        .collect::<Vec<_>>();
    let orientation = normal[axis].signum();
    if normal[axis].abs() < 1e-17 {
        return Err("invalidPolygon");
    }
    *budget = budget.checked_sub(n * n).ok_or("budget")?;
    for i in 0..n {
        let a = flat[i];
        let b = flat[(i + 1) % n];
        for j in i + 2..n {
            if i == 0 && j == n - 1 {
                continue;
            }
            let c = flat[j];
            let d = flat[(j + 1) % n];
            if area(a, b, c) * area(a, b, d) <= 0.
                && area(c, d, a) * area(c, d, b) <= 0.
                && (0..2)
                    .all(|k| a[k].min(b[k]) <= c[k].max(d[k]) && c[k].min(d[k]) <= a[k].max(b[k]))
            {
                return Err("invalidPolygon");
            }
        }
    }
    let mut live = (0..n).collect::<Vec<_>>();
    let mut faces = Vec::with_capacity(n - 2);
    while live.len() > 3 {
        let n = live.len();
        let mut found = false;
        for i in 0..n {
            *budget = budget.checked_sub(n).ok_or("budget")?;
            let tri = [live[(i + n - 1) % n], live[i], live[(i + 1) % n]];
            let [a, b, c] = tri.map(|i| flat[i]);
            if area(a, b, c) * orientation <= 0. {
                continue;
            }
            if live.iter().any(|&j| {
                !tri.contains(&j)
                    && area(a, b, flat[j]) * orientation >= 0.
                    && area(b, c, flat[j]) * orientation >= 0.
                    && area(c, a, flat[j]) * orientation >= 0.
            }) {
                continue;
            }
            faces.push(tri);
            live.remove(i);
            found = true;
            break;
        }
        if !found {
            return Err("invalidPolygon");
        }
    }
    faces.push([live[0], live[1], live[2]]);
    Ok(faces)
}
pub fn polygon(
    scene: &mut Scene,
    points: &[V3],
    uv: &[Uv],
    slot: Option<usize>,
    budget: &mut usize,
) -> Inspect<()> {
    if uv.len() != points.len() {
        return Err("invalidGeometry");
    }
    if let ([a, b, c], [d, e, f]) = (points, uv) {
        return scene.add([*a, *b, *c], [*d, *e, *f], slot);
    }
    for indices in triangulate(points, budget)? {
        scene.add(indices.map(|i| points[i]), indices.map(|i| uv[i]), slot)?;
    }
    Ok(())
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn simple_concavity_without_self_crossings() {
        let mut pts = [
            [0., 0., 0.],
            [4., 0., 0.],
            [4., 4., 0.],
            [3., 1., 0.],
            [0., 4., 0.],
        ];
        for _ in 0..2 {
            let tris = triangulate(&pts, &mut 1000).unwrap();
            assert_eq!(tris.len(), 3);
            let projected = pts.map(|v| [v[0], v[1]]);
            let total = tris
                .iter()
                .map(|t| area(projected[t[0]], projected[t[1]], projected[t[2]]).abs() / 2.)
                .sum::<f64>();
            assert_eq!(total, 10.);
            pts.reverse();
        }
        assert!(triangulate(&pts, &mut 1).is_err());
        pts.swap(1, 2);
        assert!(triangulate(&pts, &mut 1000).is_err());
    }
}
