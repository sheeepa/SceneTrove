//! Protocol 1.0. All messages are bounded UTF-8 frames. No extension-supplied executable is resolved.
use serde::{Deserialize, Serialize};
use shijing_application::extensions::Protocol;
use shijing_domain::{Error, Result, extensions::*};
use std::io::{Read, Write};
pub struct Codec(pub fn(&[u8]) -> Result<[u8; 32]>);

#[derive(Deserialize)]
#[serde(deny_unknown_fields, rename_all = "camelCase")]
struct Document {
    id: String,
    publisher: String,
    version: u32,
    major: u16,
    minor: u16,
    min_host: u16,
    max_host: u16,
    platform: String,
    entry: String,
    capabilities: Vec<String>,
    permissions: Vec<String>,
    dependencies: Vec<String>,
    recipe: String,
    sha256: String,
}
#[derive(Debug, Clone, Serialize, Deserialize, PartialEq)]
#[serde(deny_unknown_fields)]
struct Rule {
    field: String,
    min: u32,
    max: u32,
    required: bool,
}
fn package(data: &str) -> Result<Document> {
    if data.len() > PACKAGE {
        return Err(Error::Blocked);
    }
    let d: Document = serde_json::from_str(data).map_err(|_| Error::InvalidInput)?;
    if d.major != MAJOR
        || !(d.min_host..=d.max_host).contains(&HOST)
        || d.platform != "windows-x64"
        || d.entry != "builtin:validate-v1"
        || !d.dependencies.is_empty()
        || d.permissions != ["measurements"]
        || d.capabilities.len() > 8
        || !d.capabilities.iter().any(|k| k == "validate")
        || !d.capabilities.iter().all(|k| key(k))
        || d.recipe.len() > 4096
    {
        return Err(Error::CapabilityDenied);
    }
    Ok(d)
}
fn program(items: Vec<Rule>) -> Result<Vec<Check>> {
    let mut seen = [false; 7];
    if items.is_empty() || items.len() > 7 {
        return Err(Error::InvalidInput);
    }
    items
        .into_iter()
        .map(|r| {
            let i = FIELDS
                .iter()
                .position(|&s| s == r.field)
                .ok_or(Error::InvalidInput)?;
            if seen[i] || r.min > r.max || r.max > i32::MAX as u32 {
                return Err(Error::InvalidInput);
            }
            seen[i] = true;
            Ok(Check {
                field: i,
                low: r.min,
                high: r.max,
                required: r.required,
            })
        })
        .collect()
}
#[derive(Serialize, Deserialize, Debug, Clone, PartialEq, Eq)]
#[serde(deny_unknown_fields, rename_all = "camelCase")]
struct Binding {
    request_id: String,
    input_token: String,
    scope: u64,
    catalog: u64,
    revision: u64,
    generation: u64,
    deadline_ms: u64,
    budget: usize,
}
impl Binding {
    fn request(q: &Request) -> Self {
        Self {
            request_id: q.operation.clone(),
            input_token: q.token.clone(),
            scope: q.scope,
            catalog: q.catalog,
            revision: q.revision,
            generation: q.generation,
            deadline_ms: DEADLINE,
            budget: MESSAGE,
        }
    }
}
#[derive(Serialize, Deserialize, Debug, Clone, PartialEq, Eq)]
#[serde(deny_unknown_fields)]
struct Hello {
    operation: String,
    major: u16,
    minor: u16,
    capabilities: Vec<String>,
    bind: Binding,
}
#[derive(Serialize, Deserialize)]
#[serde(deny_unknown_fields)]
struct Task {
    operation: String,
    bind: Binding,
    rules: Vec<Rule>,
    measurements: Values,
}
#[derive(Serialize, Deserialize)]
#[serde(deny_unknown_fields)]
struct Outcome {
    operation: String,
    bind: Binding,
    status: String,
    notes: Vec<String>,
}

fn encode<T: Serialize>(object: &T) -> Result<Vec<u8>> {
    let bytes = serde_json::to_vec(object).map_err(|_| Error::InvalidInput)?;
    if bytes.len() > MESSAGE {
        return Err(Error::Blocked);
    }
    Ok(bytes)
}
fn parse<T: serde::de::DeserializeOwned>(bytes: &[u8]) -> Result<T> {
    if bytes.is_empty() || bytes.len() > MESSAGE {
        return Err(Error::Blocked);
    }
    serde_json::from_slice(bytes).map_err(|_| Error::Blocked)
}
fn handshake(m: &Manifest, q: &Request) -> Hello {
    Hello {
        operation: "hello".into(),
        major: MAJOR,
        minor: m.minor,
        capabilities: vec!["validate".into()],
        bind: Binding::request(q),
    }
}
fn negotiate_minor(requested: u16, supported: u16) -> u16 {
    requested.min(supported)
}
impl Protocol for Codec {
    fn parse(&self, data: &str) -> Result<Manifest> {
        let doc = package(data)?;
        let checksum = (self.0)(doc.recipe.as_bytes())?
            .iter()
            .map(|v| format!("{v:02x}"))
            .collect::<String>();
        if checksum != doc.sha256 {
            return Err(Error::Blocked);
        }
        let rules = program(serde_json::from_str(&doc.recipe).map_err(|_| Error::InvalidInput)?)?;
        let m = Manifest {
            id: doc.id,
            publisher: doc.publisher,
            version: doc.version,
            minor: negotiate_minor(doc.minor, MINOR),
            rules,
            data: data.into(),
            digest: (self.0)(data.as_bytes())?,
        };
        m.validate()?;
        Ok(m)
    }
    fn hello(&self, m: &Manifest, q: &Request) -> Result<Vec<u8>> {
        encode(&handshake(m, q))
    }
    fn payload(&self, m: &Manifest, q: &Request, response: &[u8]) -> Result<Vec<u8>> {
        let ack: Hello = parse(response)?;
        let mut expected = handshake(m, q);
        expected.operation = "ready".into();
        if ack != expected {
            return Err(Error::CapabilityDenied);
        }
        let mut measurements = [None; 7];
        let rules = m
            .rules
            .iter()
            .map(|r| {
                measurements[r.field] = q.values[r.field];
                Rule {
                    field: FIELDS[r.field].into(),
                    min: r.low,
                    max: r.high,
                    required: r.required,
                }
            })
            .collect();
        encode(&Task {
            operation: "validate".into(),
            bind: expected.bind,
            rules,
            measurements,
        })
    }
    fn verify(&self, m: &Manifest, q: &Request, bytes: &[u8]) -> Result<Vec<Response>> {
        let result: Outcome = parse(bytes)?;
        if result.operation != "validate"
            || result.status != "completed"
            || result.bind != Binding::request(q)
            || result.notes.len() != m.rules.len()
        {
            return Err(Error::Blocked);
        }
        m.rules
            .iter()
            .zip(result.notes)
            .map(|(check, found)| {
                let note = check.outcome(&q.values);
                if note != found {
                    return Err(Error::Blocked);
                }
                Ok(Response {
                    field: FIELDS[check.field],
                    value: q.values[check.field],
                    low: check.low,
                    high: check.high,
                    note,
                })
            })
            .collect()
    }
}

fn send(out: &mut impl Write, bytes: &[u8]) -> Result<()> {
    out.write_all(&(bytes.len() as u32).to_le_bytes())
        .and_then(|_| out.write_all(bytes))
        .and_then(|_| out.flush())
        .map_err(|_| Error::Blocked)
}
fn read(input: &mut impl Read) -> Result<Vec<u8>> {
    let mut raw = [0; 4];
    input.read_exact(&mut raw).map_err(|_| Error::Blocked)?;
    let n = u32::from_le_bytes(raw) as usize;
    if !(1..=MESSAGE).contains(&n) {
        return Err(Error::Blocked);
    }
    let mut buf = vec![0; n];
    input.read_exact(&mut buf).map_err(|_| Error::Blocked)?;
    Ok(buf)
}
pub fn serve(mut input: impl Read, mut output: impl Write) -> Result<()> {
    let mut hello: Hello = parse(&read(&mut input)?)?;
    if hello.major != MAJOR
        || hello.minor != MINOR
        || hello.operation != "hello"
        || hello.capabilities != ["validate"]
        || hello.bind.budget != MESSAGE
        || hello.bind.deadline_ms != DEADLINE
        || hello.bind.input_token.len() != 64
        || hello.bind.request_id.len() > 96
    {
        return Err(Error::CapabilityDenied);
    }
    hello.operation = "ready".into();
    send(&mut output, &encode(&hello)?)?;
    let task: Task = parse(&read(&mut input)?)?;
    if task.operation != "validate" || task.bind != hello.bind {
        return Err(Error::Blocked);
    }
    let rules = program(task.rules)?;
    let result = Outcome {
        operation: task.operation,
        bind: hello.bind,
        status: "completed".into(),
        notes: rules
            .iter()
            .map(|r| r.outcome(&task.measurements).into())
            .collect(),
    };
    send(&mut output, &encode(&result)?)
}

#[cfg(test)]
mod tests {
    use super::*;
    use serde_json::json;
    #[test]
    fn wrong_scope_role_output_and_extra_fields() {
        let wire = Codec(|_| Ok([0; 32]));
        let m = Manifest {
            id: "local.demo".into(),
            publisher: "artist".into(),
            version: 1,
            minor: 0,
            rules: vec![Check {
                field: 2,
                low: 1,
                high: 920,
                required: true,
            }],
            data: String::new(),
            digest: [0; 32],
        };
        let q = Request {
            operation: "a".repeat(32),
            token: "b".repeat(64),
            scope: 1,
            catalog: 2,
            revision: 3,
            generation: 4,
            values: [Some(5000), None, Some(1000), None, None, None, None],
        };
        let mut ack = handshake(&m, &q);
        ack.operation = "ready".into();
        let body = wire.payload(&m, &q, &encode(&ack).unwrap()).unwrap();
        let checked: Task = parse(&body).unwrap();
        assert_eq!(checked.measurements[0], None);
        assert_eq!(checked.measurements[2], Some(1000));
        let mut output =
            json!({"bind":ack.bind,"status":"completed","operation":"validate","notes":["high"]});
        assert!(wire.verify(&m, &q, &encode(&output).unwrap()).is_ok());
        output["notes"] = json!(["ok"]);
        assert!(wire.verify(&m, &q, &encode(&output).unwrap()).is_err());
        output["notes"] = json!(["high"]);
        output["path"] = json!("unknown");
        assert!(wire.verify(&m, &q, &encode(&output).unwrap()).is_err());
        ack.bind.scope += 1;
        assert!(wire.payload(&m, &q, &encode(&ack).unwrap()).is_err());
        ack.bind.scope -= 1;
        ack.capabilities.push("write".into());
        assert!(wire.payload(&m, &q, &encode(&ack).unwrap()).is_err());
        assert!(serve(&u32::MAX.to_le_bytes()[..], vec![]).is_err());
    }
}
