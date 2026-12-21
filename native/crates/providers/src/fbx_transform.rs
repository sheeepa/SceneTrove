//! Compose static FBX nodes in local space. Geometric transforms never affect children.
use crate::{fbx_data::Node, mesh::*};
use shijing_application::formats::Inspect;
fn scalar(n: &Node, k: &str, default: f64) -> Inspect<f64> {
    match n.property(k) {
        Some(v) => v.at(4)?.number(),
        None => Ok(default),
    }
}
pub fn triple(n: &Node, k: &str, fallback: f64) -> Inspect<V3> {
    if let Some(v) = n.property(k) {
        Ok([v.at(4)?.number()?, v.at(5)?.number()?, v.at(6)?.number()?])
    } else {
        Ok([fallback; 3])
    }
}
fn movement(t: V3) -> Matrix {
    let mut out = ID;
    out[12..15].copy_from_slice(&t);
    out
}
fn scaling(s: V3) -> Matrix {
    let mut out = ID;
    for i in 0..3 {
        out[i * 5] = s[i]
    }
    out
}
fn rotation(r: V3, order: usize, inverse: bool) -> Inspect<Matrix> {
    let order = [
        [0usize, 1, 2],
        [0, 2, 1],
        [1, 2, 0],
        [1, 0, 2],
        [2, 0, 1],
        [2, 1, 0],
    ]
    .get(order)
    .copied()
    .ok_or("transformStack")?;
    let mut result = ID;
    for i in order {
        let j = (i + 1) % 3;
        let k = (i + 2) % 3;
        let (s, c) = r[i].to_radians().sin_cos();
        let mut local = ID;
        local[j * 5] = c;
        local[k * 5] = c;
        local[4 * j + k] = s;
        local[4 * k + j] = -s;
        result = compose(local, result);
    }
    if inverse {
        return Ok(std::array::from_fn(|i| result[i / 4 + (i % 4) * 4]));
    }
    Ok(result)
}
fn stack<const N: usize>(ops: [Matrix; N]) -> Matrix {
    ops.into_iter().fold(ID, compose)
}
pub fn model(n: &Node, parent: Matrix) -> Inspect<(Matrix, Matrix)> {
    let order = scalar(n, "RotationOrder", 0.)?;
    if order.fract() != 0. || !(0.0..=5.).contains(&order) {
        return Err("transformStack");
    }
    let inherited = scalar(n, "InheritType", 0.)?;
    let scales = [0, 4, 8].map(|i| {
        dot(
            [parent[i], parent[i + 1], parent[i + 2]],
            [parent[i], parent[i + 1], parent[i + 2]],
        )
    });
    if inherited != 1.
        && (inherited != 0.
            || (scales[0] - scales[1]).abs() > 1e-7
            || (scales[1] - scales[2]).abs() > 1e-7)
    {
        return Err("transformStack");
    }
    let rot = triple(n, "RotationPivot", 0.)?;
    let sp = triple(n, "ScalingPivot", 0.)?;
    let xyz = |key| triple(n, key, 0.);
    let world = stack([
        parent,
        movement(xyz("Lcl Translation")?),
        movement(xyz("RotationOffset")?),
        movement(rot),
        rotation(xyz("PreRotation")?, 0, false)?,
        rotation(xyz("Lcl Rotation")?, order as usize, false)?,
        rotation(xyz("PostRotation")?, 0, true)?,
        movement(rot.map(|n| -n)),
        movement(xyz("ScalingOffset")?),
        movement(sp),
        scaling(triple(n, "Lcl Scaling", 1.)?),
        movement(sp.map(|n| -n)),
    ]);
    if world.iter().any(|v| !v.is_finite() || v.abs() > 1e11) {
        return Err("badTransform");
    }
    let mesh = stack([
        world,
        movement(xyz("GeometricTranslation")?),
        rotation(xyz("GeometricRotation")?, 0, false)?,
        scaling(triple(n, "GeometricScaling", 1.)?),
    ]);
    Ok((world, mesh))
}
#[derive(Clone, Copy)]
pub struct Space {
    axes: [(usize, f64); 3],
    pub mm: Option<f64>,
}
impl Space {
    pub fn settings(n: &Node) -> Inspect<Self> {
        let read = |key: &str, sign: &str| -> Inspect<(usize, f64)> {
            let i = scalar(n, key, -1.)?;
            let s = scalar(n, sign, 0.)?;
            if !matches!(i, 0. | 1. | 2.) || s.abs() != 1. {
                return Err("invalidAxis");
            }
            Ok((i as usize, s))
        };
        let x = read("CoordAxis", "CoordAxisSign")?;
        let (f, s) = read("FrontAxis", "FrontAxisSign")?;
        let z = read("UpAxis", "UpAxisSign")?;
        if x.0 == z.0 || x.0 == f || z.0 == f {
            return Err("invalidAxis");
        }
        let mm = n
            .property("UnitScaleFactor")
            .map(|v| -> Inspect<f64> { Ok(10. * v.at(4)?.number()?) })
            .transpose()?;
        if mm.is_some_and(|v| !(0.000001..=1e8).contains(&v)) {
            return Err("invalidUnit");
        }
        Ok(Self {
            axes: [x, (f, -s), z],
            mm,
        })
    }
    pub fn label(&self) -> String {
        let (axis, sign) = self.axes[2];
        format!(
            "{}{} → Z+",
            ["X", "Y", "Z"][axis],
            if sign > 0. { "+" } else { "-" }
        )
    }
    pub fn convert(&self, p: V3) -> V3 {
        self.axes.map(|(i, s)| p[i] * s)
    }
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn pre_and_post_cancel_preserving_pivot() {
        let q = rotation([30., 20., 50.], 0, false).unwrap();
        let p = rotation([30., 20., 50.], 0, true).unwrap();
        let m = stack([
            movement([3., 2., 1.]),
            q,
            p,
            scaling([-1., 2., 1.]),
            movement([-3., -2., -1.]),
        ]);
        let v = point(&m, [4., 2., 1.]);
        for (actual, expected) in v.iter().zip([2., 2., 1.]) {
            assert!((actual - expected).abs() < 1e-6);
        }
    }
}
