//! glTF 2.0 container, checked buffer views, interleaved scalar and vector access.
use serde_json::Value;
use shijing_application::formats::{Inputs, Inspect, MAX_BYTES, MAX_FILE, MAX_TRIANGLES};
pub fn list<'a>(v: &'a Value, k: &str) -> Inspect<&'a [Value]> {
    match v.get(k) {
        None => Ok(&[]),
        Some(Value::Array(a)) if a.len() <= 8192 => Ok(a),
        _ => Err("invalidTable"),
    }
}
pub fn index(v: &Value) -> Inspect<usize> {
    v.as_u64()
        .filter(|v| *v <= u32::MAX as u64)
        .map(|v| v as usize)
        .ok_or("badIndex")
}
pub fn at<'a>(arr: &'a [Value], item: &Value) -> Inspect<&'a Value> {
    arr.get(index(item)?).ok_or("badIndex")
}
pub fn get(v: &Value, k: &str, fallback: usize) -> Inspect<usize> {
    v.get(k)
        .map(index)
        .transpose()
        .map(|i| i.unwrap_or(fallback))
}
fn word(b: &[u8]) -> Inspect<usize> {
    Ok(u32::from_le_bytes(
        b.get(..4)
            .ok_or("badContainer")?
            .try_into()
            .map_err(|_| "badContainer")?,
    ) as usize)
}
fn chunk<'a>(bytes: &'a [u8], kind: &[u8; 4]) -> Inspect<(&'a [u8], &'a [u8])> {
    let len = word(bytes)?;
    if !len.is_multiple_of(4) || bytes.get(4..8) != Some(kind.as_slice()) || bytes.len() < len + 8 {
        return Err("badContainer");
    }
    Ok(bytes[8..].split_at(len))
}
pub fn document(data: &[u8], glb: bool) -> Inspect<(Value, &[u8])> {
    let (raw, bin) = if glb {
        if data.len() < 20
            || &data[0..4] != b"glTF"
            || word(&data[4..])? != 2
            || word(&data[8..])? != data.len()
        {
            return Err("badContainer");
        }
        let (raw, more) = chunk(&data[12..], b"JSON")?;
        let (bin, tail) = if more.is_empty() {
            (&[][..], &[][..])
        } else {
            chunk(more, b"BIN\0")?
        };
        if !tail.is_empty() {
            return Err("extraChunk");
        }
        (raw, bin)
    } else {
        (data, &[][..])
    };
    if raw.len() > 16 * 1024 * 1024
        || raw
            .iter()
            .filter(|v| matches!(v, b'{' | b'[' | b',' | b':'))
            .take(400001)
            .count()
            > 400000
    {
        return Err("budget");
    }
    let v: Value = serde_json::from_slice(raw).map_err(|_| "invalidJson")?;
    if v["asset"]["version"] != "2.0" || v["asset"].get("minVersion").is_some_and(|s| s != "2.0") {
        return Err("unsupportedVersion");
    }
    if !list(&v, "extensionsRequired")?.is_empty() {
        return Err("requiredExtension");
    }
    if !list(&v, "skins")?.is_empty() || !list(&v, "animations")?.is_empty() {
        return Err("animated");
    }
    Ok((v, bin))
}
fn sextet(c: u8) -> Inspect<u32> {
    Ok(match c {
        b'A'..=b'Z' => c - b'A',
        b'a'..=b'z' => c - b'a' + 26,
        b'0'..=b'9' => c - b'0' + 52,
        b'+' => 62,
        b'/' => 63,
        _ => return Err("invalidData"),
    } as u32)
}
pub fn embedded(data: &str, picture: bool) -> Inspect<Vec<u8>> {
    let (mime, encoded) = data.split_once(";base64,").ok_or("invalidData")?;
    if !(if picture {
        matches!(mime, "data:image/png" | "data:image/jpeg")
    } else {
        matches!(
            mime,
            "data:application/octet-stream" | "data:application/gltf-buffer"
        )
    }) {
        return Err("invalidData");
    }
    if encoded.is_empty() || !encoded.len().is_multiple_of(4) || encoded.len() / 4 * 3 > MAX_FILE {
        return Err("invalidData");
    }
    let mut out = Vec::with_capacity(encoded.len() / 4 * 3);
    for (i, q) in encoded.as_bytes().as_chunks::<4>().0.iter().enumerate() {
        let pad = if q[3] != b'=' {
            0
        } else if q[2] == b'=' {
            2
        } else {
            1
        };
        if pad > 0 && (i + 1) * 4 != encoded.len() {
            return Err("invalidData");
        }
        let mut value = 0;
        for b in q.iter().take(4 - pad) {
            value = (value << 6) | sextet(*b)?;
        }
        if value & ((1 << (2 * pad)) - 1) != 0 {
            return Err("invalidData");
        }
        value <<= 6 * pad;
        out.extend_from_slice(&value.to_be_bytes()[1..4 - pad]);
    }
    Ok(out)
}
pub struct Buffers<'a> {
    pub doc: &'a Value,
    bins: Vec<Vec<u8>>,
}
impl<'a> Buffers<'a> {
    pub fn load(doc: &'a Value, bin: &[u8], access: &mut dyn Inputs) -> Inspect<Self> {
        let mut bins = Vec::new();
        let mut bytes = MAX_BYTES;
        for (i, b) in list(doc, "buffers")?.iter().enumerate() {
            let n = index(&b["byteLength"])?;
            if n == 0 || n > MAX_FILE || n > bytes {
                return Err("budget");
            }
            bytes -= n;
            let data = match b.get("uri") {
                Some(Value::String(uri)) if uri.starts_with("data:") => embedded(uri, false)?,
                Some(Value::String(uri)) => {
                    access.read("", uri, "buffer")?.ok_or("missingBuffer")?
                }
                None if i == 0 && bin.len() >= n && bin.len() - n <= 3 => bin[..n].to_vec(),
                _ => return Err("badBuffer"),
            };
            if data.len() != n {
                return Err("badBuffer");
            }
            bins.push(data)
        }
        let data = Self { doc, bins };
        for view in list(doc, "bufferViews")? {
            data.bytes(view)?;
        }
        Ok(data)
    }
    pub fn bytes(&self, view: &Value) -> Inspect<&[u8]> {
        let input = self.bins.get(index(&view["buffer"])?).ok_or("badIndex")?;
        let start = get(view, "byteOffset", 0)?;
        let len = index(&view["byteLength"])?;
        if len == 0 {
            return Err("badBuffer");
        }
        input.get(start..start + len).ok_or("badBuffer")
    }
    pub fn elements(&self, id: &Value, kind: &str) -> Inspect<Elements<'_>> {
        let a = at(list(self.doc, "accessors")?, id)?;
        if a.get("sparse").is_some() {
            return Err("sparse");
        }
        if a["type"] != kind {
            return Err("badAccessor");
        }
        let v = at(list(self.doc, "bufferViews")?, &a["bufferView"])?;
        let count = index(&a["count"])?;
        if count == 0 || count > 3 * MAX_TRIANGLES {
            return Err("budget");
        }
        let component = index(&a["componentType"])?;
        let normalized = a.get("normalized").is_some_and(|n| n == true);
        let width = match (kind, component, normalized) {
            ("SCALAR", 5121, false) | ("VEC2", 5121, true) => 1,
            ("SCALAR", 5123, false) | ("VEC2", 5123, true) => 2,
            ("SCALAR", 5125, false) | ("VEC2" | "VEC3", 5126, false) => 4,
            _ => return Err("badComponent"),
        };
        let size = width
            * match kind {
                "SCALAR" => 1,
                "VEC2" => 2,
                _ => 3,
            };
        let stride = get(v, "byteStride", size)?;
        let start = get(a, "byteOffset", 0)?;
        if stride < size
            || (v.get("byteStride").is_some()
                && (kind == "SCALAR" || !stride.is_multiple_of(4) || stride > 252))
            || !(get(v, "byteOffset", 0)? + start).is_multiple_of(width)
            || !start.is_multiple_of(width)
        {
            return Err("badStride");
        }
        let data = self
            .bytes(v)?
            .get(start..start + (count - 1) * stride + size)
            .ok_or("truncated")?;
        Ok(Elements {
            data,
            count,
            stride,
            width,
            component,
        })
    }
}
pub struct Elements<'a> {
    data: &'a [u8],
    pub count: usize,
    stride: usize,
    width: usize,
    component: usize,
}
impl Elements<'_> {
    pub fn number(&self, at: usize, k: usize) -> Inspect<f64> {
        if at >= self.count {
            return Err("badIndex");
        }
        let offset = at * self.stride + k * self.width;
        let b = self
            .data
            .get(offset..offset + self.width)
            .ok_or("truncated")?;
        let val = match self.component {
            5121 => b[0] as f64,
            5123 => u16::from_le_bytes([b[0], b[1]]) as f64,
            5125 => word(b)? as f64,
            _ => f32::from_bits(word(b)? as u32) as f64,
        };
        if val.is_finite() {
            Ok(val)
        } else {
            Err("invalidGeometry")
        }
    }
    pub fn uv(&self, i: usize) -> Inspect<[f64; 2]> {
        let n = match self.width {
            1 => 255.,
            2 => 65535.,
            _ => 1.,
        };
        Ok([self.number(i, 0)? / n, self.number(i, 1)? / n])
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn strict_embedded_and_glb() {
        for (code, data) in [("Zg==", "f"), ("Zm8=", "fo"), ("Zm9v", "foo")] {
            assert_eq!(
                embedded(
                    &format!("data:application/octet-stream;base64,{code}"),
                    false
                )
                .unwrap(),
                data.as_bytes()
            );
        }
        for code in ["Zg=A", "Zg==AAAA", "Zg-A", "Zh=="] {
            assert!(embedded(&format!("data:image/png;base64,{code}"), true).is_err())
        }
        assert!(embedded("data:text/html;base64,Zm9v", false).is_err());
        assert!(document(b"glTF", true).is_err());
        assert!(
            document(
                br#"{"asset":{"version":"2.0"},"extensionsRequired":["unknown"]}"#,
                false
            )
            .is_err()
        );
    }
}
