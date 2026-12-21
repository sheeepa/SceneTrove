//! ApproxSize is a rounded editor tag in centimetres. Unknown axes stay unknown.
use crate::packages::Metadata;
#[derive(Default, Debug, PartialEq, Eq)]
pub struct Geometry {
    pub axes: [Option<u32>; 3],
    pub lods: Option<u32>,
    pub triangles: Option<u32>,
    pub slots: Option<u32>,
}
fn count(raw: &str) -> Option<u32> {
    if raw.is_empty() || !raw.bytes().all(|b| b.is_ascii_digit()) {
        return None;
    }
    raw.parse::<u32>().ok().filter(|&n| n != 0)
}
pub fn dimensions(raw: &str) -> [Option<u32>; 3] {
    let mut it = raw.trim().split(['x', 'X', '×']);
    let Some(first) = it.next() else {
        return [None; 3];
    };
    let Some(second) = it.next() else {
        return [None; 3];
    };
    let Some(third) = it.next() else {
        return [None; 3];
    };
    if it.next().is_some() {
        return [None; 3];
    }
    let parts = [first, second, third];
    if parts
        .iter()
        .any(|s| s.is_empty() || s.len() > 10 || !s.bytes().all(|b| b.is_ascii_digit()))
    {
        return [None; 3];
    }
    parts.map(|s| count(s)?.checked_mul(10).filter(|&v| v <= i32::MAX as u32))
}
impl Metadata {
    pub fn geometry(&self) -> Geometry {
        if !matches!(self.classification(), "staticMesh" | "skeletalMesh") {
            return Geometry::default();
        }
        let number = |k: &str| self.tags.get(k).and_then(|s| count(s));
        Geometry {
            axes: self
                .tags
                .get("ApproxSize")
                .map(|s| dimensions(s))
                .unwrap_or_default(),
            lods: number("LODs"),
            triangles: number("Triangles"),
            slots: number("Materials"),
        }
    }
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn missing_and_overflow() {
        assert_eq!(dimensions("102x0×300"), [Some(1020), None, Some(3000)]);
        assert_eq!(dimensions("0X0x0"), [None; 3]);
        assert_eq!(dimensions("1x2x4294967295"), [Some(10), Some(20), None]);
        for bad in ["", "1x0", "2x-1x3", "1x2x3x4", "1e3x4x5"] {
            assert_eq!(dimensions(bad), [None; 3]);
        }
        let mut m = Metadata {
            status: "matched".into(),
            exported: "Blueprint".into(),
            ..Default::default()
        };
        m.tags.insert("ApproxSize".into(), "1x2x3".into());
        assert_eq!(m.geometry(), Geometry::default());
    }
}
