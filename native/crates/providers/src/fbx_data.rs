//! Read-only FBX nodes. Accept common 7.x binary tables and bounded ASCII records.
use shijing_application::formats::Inspect;
const BAD: &str = "badFbx";
const MAX: usize = 96 * 1024 * 1024;

#[derive(Debug)]
pub enum Value {
    Id(i64),
    Number(f64),
    Text(String),
    Integers(Vec<i32>),
    Numbers(Vec<f64>),
    Ignored,
}
impl Value {
    pub fn text(&self) -> Inspect<&str> {
        if let Self::Text(s) = self {
            Ok(s)
        } else {
            Err(BAD)
        }
    }
    pub fn id(&self) -> Inspect<i64> {
        if let Self::Id(v) = self {
            Ok(*v)
        } else {
            Err(BAD)
        }
    }
    pub fn number(&self) -> Inspect<f64> {
        match self {
            Self::Id(i) => Ok(*i as f64),
            Self::Number(v) if v.is_finite() => Ok(*v),
            _ => Err(BAD),
        }
    }
}
#[derive(Debug)]
pub struct Node {
    pub tag: String,
    pub values: Vec<Value>,
    pub children: Vec<Node>,
}
impl Node {
    pub fn child(&self, name: &str) -> Option<&Self> {
        self.children.iter().find(|x| x.tag == name)
    }
    pub fn named(&self, name: &str) -> Inspect<&Self> {
        self.child(name).ok_or(BAD)
    }
    pub fn at(&self, i: usize) -> Inspect<&Value> {
        self.values.get(i).ok_or(BAD)
    }
    pub fn label(&self) -> Inspect<&str> {
        self.at(0)?.text()
    }
    pub fn property(&self, name: &str) -> Option<&Self> {
        self.child("Properties70")?
            .children
            .iter()
            .find(|p| p.tag == "P" && p.label() == Ok(name))
    }
    pub fn ints(&self) -> Inspect<&[i32]> {
        if let Value::Integers(v) = self.at(0)? {
            Ok(v)
        } else {
            Err(BAD)
        }
    }
    pub fn numbers(&self) -> Inspect<&[f64]> {
        if let Value::Numbers(v) = self.at(0)? {
            Ok(v)
        } else {
            Err(BAD)
        }
    }
}

struct Binary<'a> {
    raw: &'a [u8],
    p: usize,
    wide: bool,
    remaining: usize,
    entries: usize,
}
impl<'a> Binary<'a> {
    fn take(&mut self, size: usize) -> Inspect<&'a [u8]> {
        let end = self.p.checked_add(size).ok_or(BAD)?;
        let buf = self.raw.get(self.p..end).ok_or(BAD)?;
        self.p = end;
        Ok(buf)
    }
    fn bytes<const N: usize>(&mut self) -> Inspect<[u8; N]> {
        self.take(N)?.try_into().map_err(|_| BAD)
    }
    fn len(&mut self) -> Inspect<usize> {
        Ok(u32::from_le_bytes(self.bytes()?) as usize)
    }
    fn offset(&mut self) -> Inspect<usize> {
        if self.wide {
            usize::try_from(u64::from_le_bytes(self.bytes()?)).map_err(|_| BAD)
        } else {
            self.len()
        }
    }
    fn txt(&mut self, n: usize) -> Inspect<String> {
        if n > 1024 * 1024 {
            return Err("budget");
        }
        let raw = self.take(n)?.split(|c| *c == 0).next().ok_or(BAD)?;
        Ok(std::str::from_utf8(raw).map_err(|_| "textEncoding")?.into())
    }
    fn array(&mut self, kind: u8) -> Inspect<Value> {
        let len = self.len()?;
        let flags = self.len()?;
        let packed = self.len()?;
        let width = match kind {
            b'd' | b'l' => 8,
            b'f' | b'i' => 4,
            _ => 1,
        };
        let expected = len.checked_mul(width).ok_or(BAD)?;
        self.remaining = self
            .remaining
            .checked_sub(if kind == b'f' { 2 * expected } else { expected })
            .ok_or("budget")?;
        let input = self.take(packed)?;
        let plain;
        let raw = match flags {
            0 if expected == input.len() => input,
            1 => {
                plain = crate::inflate::zlib(input, expected)?;
                &plain
            }
            _ => return Err(BAD),
        };
        Ok(match kind {
            b'i' => Value::Integers(
                raw.as_chunks::<4>()
                    .0
                    .iter()
                    .copied()
                    .map(i32::from_le_bytes)
                    .collect(),
            ),
            b'd' => Value::Numbers(
                raw.as_chunks::<8>()
                    .0
                    .iter()
                    .copied()
                    .map(f64::from_le_bytes)
                    .collect(),
            ),
            b'f' => Value::Numbers(
                raw.as_chunks::<4>()
                    .0
                    .iter()
                    .copied()
                    .map(|b| f32::from_le_bytes(b) as f64)
                    .collect(),
            ),
            _ => Value::Ignored,
        })
    }
    fn value(&mut self) -> Inspect<Value> {
        let c = self.take(1)?[0];
        Ok(match c {
            b'C' | b'B' => Value::Id(self.take(1)?[0] as i64),
            b'Y' => Value::Id(i16::from_le_bytes(self.bytes()?) as i64),
            b'I' => Value::Id(i32::from_le_bytes(self.bytes()?) as i64),
            b'L' => Value::Id(i64::from_le_bytes(self.bytes()?)),
            b'F' => Value::Number(f32::from_le_bytes(self.bytes()?) as f64),
            b'D' => Value::Number(f64::from_le_bytes(self.bytes()?)),
            b'S' => {
                let len = self.len()?;
                Value::Text(self.txt(len)?)
            }
            b'R' => {
                let len = self.len()?;
                self.take(len)?;
                Value::Ignored
            }
            b'd' | b'f' | b'i' | b'l' | b'b' | b'c' => self.array(c)?,
            _ => return Err(BAD),
        })
    }
    fn nodes(&mut self, limit: usize, depth: u32) -> Inspect<Vec<Node>> {
        if depth > 64 {
            return Err("budget");
        }
        let mut nodes = Vec::new();
        while self.p < limit {
            let end = self.offset()?;
            let count = self.offset()?;
            let len = self.offset()?;
            let name = self.take(1)?[0] as usize;
            if end == 0 {
                if count != 0 || len != 0 || name != 0 || (depth != 0 && self.p != limit) {
                    return Err(BAD);
                }
                return Ok(nodes);
            }
            if end <= self.p || end > limit || len > end - self.p || count > 4096 {
                return Err(BAD);
            }
            self.entries = self.entries.checked_sub(count + 1).ok_or("budget")?;
            let tag = self.txt(name)?;
            let stop = self.p + len;
            if stop > end {
                return Err(BAD);
            }
            let mut values = Vec::with_capacity(count);
            for _ in 0..count {
                values.push(self.value()?)
            }
            if self.p != stop {
                return Err(BAD);
            }
            let children = if stop < end {
                self.nodes(end, depth + 1)?
            } else {
                vec![]
            };
            if self.p != end {
                return Err(BAD);
            }
            nodes.push(Node {
                tag,
                values,
                children,
            })
        }
        if depth == 0 {
            return Err(BAD);
        }
        Ok(nodes)
    }
}

fn part(s: &str) -> Inspect<Value> {
    let t = s.trim();
    if t.starts_with('"') {
        if t.len() < 2 || !t.ends_with('"') {
            return Err(BAD);
        }
        return Ok(Value::Text(t[1..t.len() - 1].to_string()));
    }
    if let Ok(i) = t.parse::<i64>() {
        return Ok(Value::Id(i));
    }
    if let Ok(n) = t.parse::<f64>() {
        return Ok(Value::Number(n));
    }
    if t.len() > 256 {
        return Err("budget");
    }
    Ok(Value::Text(t.into()))
}
fn fields(s: &str) -> Inspect<Vec<Value>> {
    let mut result = vec![];
    let mut quoted = false;
    let mut start = 0;
    for (i, c) in s.char_indices() {
        if c == '"' {
            quoted = !quoted
        }
        if c == ',' && !quoted {
            if result.len() > 2048 {
                return Err("budget");
            }
            result.push(part(&s[start..i])?);
            start = i + 1;
        }
    }
    if quoted {
        return Err(BAD);
    }
    if !s[start..].trim().is_empty() {
        result.push(part(&s[start..])?)
    }
    Ok(result)
}
fn ascii(data: &[u8]) -> Inspect<Vec<Node>> {
    let text = std::str::from_utf8(data.strip_prefix(&[239, 187, 191]).unwrap_or(data))
        .map_err(|_| "textEncoding")?;
    let mut stack: Vec<Node> = vec![Node {
        tag: "root".into(),
        values: vec![],
        children: vec![],
    }];
    let mut elements = 200_000usize;
    let mut remaining = MAX;
    let mut lines = text.lines();
    while let Some(line) = lines.next() {
        let s = line.trim();
        if s.is_empty() || s.starts_with(';') {
            continue;
        }
        if s == "}" {
            let node = stack.pop().ok_or(BAD)?;
            stack.last_mut().ok_or(BAD)?.children.push(node);
            continue;
        }
        if s.len() > 1024 * 1024 || stack.len() > 64 {
            return Err("budget");
        }
        let (tag, raw) = s.split_once(':').ok_or(BAD)?;
        if tag.len() > 128 {
            return Err(BAD);
        }
        let open = raw.trim_end().ends_with('{');
        let rest = raw.trim_end_matches('{').trim();
        let mut node = Node {
            tag: tag.trim().into(),
            values: vec![],
            children: vec![],
        };
        if let Some(t) = rest.strip_prefix('*') {
            let n = t.trim().parse::<usize>().map_err(|_| BAD)?;
            if !open || n > MAX / 8 {
                return Err("budget");
            }
            remaining = remaining.checked_sub(n * 8).ok_or("budget")?;
            let is_int = matches!(
                node.tag.as_str(),
                "PolygonVertexIndex" | "UVIndex" | "Materials" | "NormalsIndex" | "Edges"
            );
            let mut integers = vec![];
            let mut floats = vec![];
            let mut first = true;
            loop {
                let mut row = lines.next().ok_or(BAD)?.trim();
                if row == "}" {
                    break;
                }
                if first {
                    row = row.strip_prefix("a:").ok_or(BAD)?;
                    first = false;
                }
                for f in row.split(',').map(str::trim).filter(|v| !v.is_empty()) {
                    if integers.len() + floats.len() >= n {
                        return Err(BAD);
                    }
                    if is_int {
                        integers.push(f.parse().map_err(|_| BAD)?)
                    } else {
                        floats.push(f.parse().map_err(|_| BAD)?)
                    }
                }
            }
            if integers.len() + floats.len() != n {
                return Err(BAD);
            }
            node.values.push(if is_int {
                Value::Integers(integers)
            } else {
                Value::Numbers(floats)
            });
        } else {
            node.values = fields(rest)?;
            if open {
                elements = elements
                    .checked_sub(1 + node.values.len())
                    .ok_or("budget")?;
                stack.push(node);
                continue;
            }
        }
        elements = elements
            .checked_sub(node.values.len() + 1)
            .ok_or("budget")?;
        stack.last_mut().ok_or(BAD)?.children.push(node)
    }
    if stack.len() != 1 {
        return Err(BAD);
    }
    Ok(stack.pop().ok_or(BAD)?.children)
}
pub fn parse(data: &[u8]) -> Inspect<(Node, String)> {
    let mut root = Node {
        tag: String::new(),
        values: vec![],
        children: vec![],
    };
    let binary = data.starts_with(b"Kaydara FBX Binary  \0\x1a\0");
    let version = if binary {
        let mut reader = Binary {
            raw: data,
            p: 23,
            wide: false,
            remaining: MAX,
            entries: 200_000,
        };
        let version = reader.len()?;
        if !(7100..=7700).contains(&version) {
            return Err("unsupportedVersion");
        }
        reader.wide = version >= 7500;
        root.children = reader.nodes(data.len(), 0)?;
        version
    } else {
        root.children = ascii(data)?;
        let v = root
            .named("FBXHeaderExtension")?
            .named("FBXVersion")?
            .at(0)?
            .id()?;
        if !(7100..=7700).contains(&v) {
            return Err("unsupportedVersion");
        }
        v as usize
    };
    Ok((
        root,
        format!("{} {}", version, if binary { "BIN" } else { "ASCII" }),
    ))
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn wide_offsets_and_terminators() {
        let mut bytes = b"Kaydara FBX Binary  \0\x1a\0".to_vec();
        bytes.extend(7500u32.to_le_bytes());
        let end = (bytes.len() + 25 + 7 + 9) as u64;
        for v in [end, 1, 9] {
            bytes.extend(v.to_le_bytes())
        }
        bytes.extend_from_slice(b"\x07ObjectsL");
        bytes.extend(i64::MAX.to_le_bytes());
        bytes.extend([0; 25]);
        let (doc, version) = parse(&bytes).unwrap();
        assert_eq!(version, "7500 BIN");
        assert_eq!(
            doc.named("Objects").unwrap().at(0).unwrap().id(),
            Ok(i64::MAX)
        );
        bytes[27] ^= 1;
        assert!(parse(&bytes).is_err());
        bytes[27] ^= 1;
        bytes.pop();
        assert!(parse(&bytes).is_err());
    }
}
