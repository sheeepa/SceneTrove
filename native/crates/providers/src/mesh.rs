//! Bounded static scene in right-handed X/right, Y/depth, Z/up coordinates.
use shijing_application::{
    formats::{Inspect, MAX_PIXELS, MAX_TRIANGLES, Report},
    media::{ImageDecoder, Pixels},
};
use shijing_domain::representation::Facts;
pub type V3 = [f64; 3];
pub type Uv = [f64; 2];
pub type Matrix = [f64; 16];
pub const ID: Matrix = [
    1., 0., 0., 0., 0., 1., 0., 0., 0., 0., 1., 0., 0., 0., 0., 1.,
];
pub fn compose(a: Matrix, b: Matrix) -> Matrix {
    std::array::from_fn(|at| {
        (0..4)
            .map(|j| a[j * 4 + at % 4] * b[(at / 4) * 4 + j])
            .sum()
    })
}
pub fn point(m: &Matrix, p: V3) -> V3 {
    std::array::from_fn(|i| m[i] * p[0] + m[i + 4] * p[1] + m[i + 8] * p[2] + m[i + 12])
}
pub fn sub(a: V3, b: V3) -> V3 {
    std::array::from_fn(|i| a[i] - b[i])
}
pub fn dot(a: V3, b: V3) -> f64 {
    a[0] * b[0] + a[1] * b[1] + a[2] * b[2]
}
pub fn cross(a: V3, b: V3) -> V3 {
    [
        a[1] * b[2] - a[2] * b[1],
        a[2] * b[0] - a[0] * b[2],
        a[0] * b[1] - a[1] * b[0],
    ]
}
pub fn normalize(v: V3) -> V3 {
    let l = dot(v, v).sqrt().max(1e-24);
    v.map(|n| n / l)
}

pub struct Face {
    pub points: [V3; 3],
    pub uv: [Uv; 3],
    pub material: Option<usize>,
}
pub struct Material {
    pub rgb: [u8; 3],
    pub image: Option<usize>,
}
pub struct Scene {
    pub faces: Vec<Face>,
    pub materials: Vec<Material>,
    pub images: Vec<Pixels>,
    pub low: V3,
    pub high: V3,
    pub facts: Facts,
    pub simplified: bool,
    budget: usize,
}
impl Scene {
    pub fn new(version: &str, unit: &str, basis: &str) -> Self {
        Self {
            faces: vec![],
            materials: vec![],
            images: vec![],
            low: [f64::INFINITY; 3],
            high: [f64::NEG_INFINITY; 3],
            facts: Facts {
                version: version.into(),
                unit: unit.into(),
                basis: basis.into(),
                status: "ready".into(),
                ..Facts::default()
            },
            simplified: false,
            budget: MAX_PIXELS,
        }
    }
    pub fn label(&mut self, role: &str, name: &str) -> Inspect<()> {
        if self.facts.parts.len() >= 2048 {
            return Err("budget");
        }
        let clean = name.chars().filter(|c| !c.is_control()).take(96).collect();
        self.facts.parts.push((role.into(), clean));
        Ok(())
    }
    pub fn texture(&mut self, bytes: &[u8], decoder: &dyn ImageDecoder) -> Option<usize> {
        if self.budget == 0 {
            return None;
        }
        let data = decoder.pixels(bytes, false)?;
        self.budget = self.budget.checked_sub(data.rgb.len())?;
        if data.width == 0
            || data.height == 0
            || data.width as u64 * data.height as u64 != data.rgb.len() as u64
        {
            return None;
        }
        let id = self.images.len();
        self.images.push(data);
        Some(id)
    }
    pub fn add(&mut self, points: [V3; 3], uv: [Uv; 3], material: Option<usize>) -> Inspect<()> {
        if self.faces.len() >= MAX_TRIANGLES {
            return Err("budget");
        }
        if uv.iter().flatten().any(|x| !x.is_finite() || x.abs() > 1e8)
            || material.is_some_and(|i| i >= self.materials.len())
        {
            return Err("invalidGeometry");
        }
        for pos in points {
            for (i, n) in pos.into_iter().enumerate() {
                if !n.is_finite() || n.abs() > 1e10 {
                    return Err("invalidGeometry");
                }
                self.low[i] = self.low[i].min(n);
                self.high[i] = self.high[i].max(n);
            }
        }
        self.faces.push(Face {
            points,
            uv,
            material,
        });
        Ok(())
    }
    pub fn finish(mut self, mm: Option<f64>) -> Inspect<Report> {
        if self.faces.is_empty() {
            return Err("noGeometry");
        }
        self.facts.triangles = Some(self.faces.len() as u32);
        self.facts.slots = Some(self.materials.len() as u32);
        let spans = sub(self.high, self.low);
        if let Some(scale) = mm {
            if !(0.0 < scale && scale.is_finite())
                || spans.iter().any(|v| v * scale > i32::MAX as f64)
            {
                return Err("invalidUnit");
            }
            self.facts.axes = spans.map(|n| Some((n * scale).round() as u32));
        } else {
            self.facts.raw = Some(spans);
            self.label(
                "rawSize",
                &format!("{:.5} × {:.5} × {:.5}", spans[0], spans[1], spans[2]),
            )?;
        }
        let png = crate::raster::still(&self);
        let reason = if png.is_none() {
            "previewUnavailable"
        } else if self.simplified || self.images.is_empty() {
            "simplified"
        } else {
            "rendered"
        };
        Ok(Report {
            facts: self.facts,
            png,
            reason,
        })
    }
}
