//! Request body is one bounded JSON header, LF, then optional explicitly selected image bytes.
//! No filesystem path or library filename is accepted over this boundary.
use crate::{Api, wire};
use serde::Deserialize;
use serde_json::{Value, json};
use shijing_application::{
    encoding::Budget,
    reference::{Mode, Request, Source},
};
use shijing_domain::{AssetId, Error, Result, Revision, binding::Digest};
use std::sync::atomic::Ordering;

#[derive(Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
struct Metadata {
    asset_id: Option<String>,
    rev: Option<String>,
    mode: String,
    modifier: String,
}

pub fn token(raw: &str) -> Result<Digest> {
    if raw.len() != 64
        || !raw
            .bytes()
            .all(|v| v.is_ascii_digit() || (b'a'..=b'f').contains(&v))
    {
        return Err(Error::InvalidInput);
    }
    let mut token = [0; 32];
    for (n, v) in token.iter_mut().enumerate() {
        *v = u8::from_str_radix(&raw[2 * n..2 * n + 2], 16).map_err(|_| Error::InvalidInput)?;
    }
    if token == [0; 32] {
        return Err(Error::InvalidInput);
    }
    Ok(token)
}

fn parse(body: &[u8]) -> Result<(Metadata, &[u8])> {
    let n = body
        .iter()
        .take(4096)
        .position(|b| *b == b'\n')
        .ok_or(Error::InvalidInput)?;
    let meta: Metadata = serde_json::from_slice(&body[..n]).map_err(|_| Error::InvalidInput)?;
    let image = &body[n + 1..];
    if meta.modifier.len() > 512 || image.len() > 8 * 1024 * 1024 {
        return Err(Error::InvalidInput);
    }
    Ok((meta, image))
}
impl Api {
    pub(super) fn prepare_image(&self, body: &[u8], request: &str) -> Result<Value> {
        let (meta, bytes) = parse(body)?;
        let mode = match meta.mode.as_str() {
            "similar" => Mode::Similar,
            "dual" => Mode::Dual,
            "neighbors" => Mode::Neighbors,
            "combined" => Mode::Combined,
            "split" => Mode::Split,
            _ => return Err(Error::InvalidInput),
        };
        let source = match (meta.asset_id, meta.rev, bytes.is_empty()) {
            (Some(id), Some(rev), true) if wire::identifier(&id) => {
                let n = rev.parse::<u64>().map_err(|_| Error::InvalidInput)?;
                if n == 0 || n.to_string() != rev {
                    return Err(Error::InvalidInput);
                }
                Source::Library(AssetId(id), Revision(n))
            }
            (None, None, false) => Source::External(bytes),
            _ => return Err(Error::InvalidInput),
        };
        let library = self.library.as_ref().ok_or(Error::CapabilityDenied)?;
        let smart = library.smart.as_ref().ok_or(Error::ProviderUnavailable)?;
        library.verify_roots()?;
        let stop = self.queries.signal(request)?;
        let now = || self.started.elapsed().as_millis() as u64;
        let budget = Budget {
            now: &now,
            cancelled: &|| stop.load(Ordering::Acquire),
            deadline_ms: now().saturating_add(90_000),
        };
        let reference = smart.reference(
            Request {
                source,
                mode,
                modifier: &meta.modifier,
                instance: &self.channel.instance,
            },
            &budget,
        )?;
        let grant = &reference.grant;
        if let Err(e) = budget.check().and_then(|_| library.verify_roots()) {
            smart.forget(grant.token)?;
            return Err(e);
        }
        let id = grant
            .token
            .iter()
            .map(|v| format!("{v:02x}"))
            .collect::<String>();
        Ok(
            json!({"token":id,"mode":meta.mode,"scopeEpoch":grant.scope.to_string(),"catalogRev":grant.catalog.to_string(),
            "indexRev":grant.index.to_string(),"expiresInMs":grant.expires_ms.saturating_sub(now()),
            "encoded":reference.encoded,"reused":reference.reused}),
        )
    }
    pub(super) fn release_image(&self, name: &str) -> Result<Value> {
        let smart = self
            .library
            .as_ref()
            .and_then(|l| l.smart.as_ref())
            .ok_or(Error::ProviderUnavailable)?;
        Ok(json!({"released":smart.forget(token(name)?)?}))
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn accepts_only_header_and_bytes_and_canonical_tokens() {
        assert!(parse(b"{\"mode\":\"similar\",\"modifier\":\"\",\"path\":\"local\"}\n").is_err());
        assert!(parse(b"{\"mode\":\"similar\",\"modifier\":\"\"}").is_err());
        assert!(parse(&[b'x'; 4097]).is_err());
        let (_, img) = parse(b"{\"mode\":\"similar\",\"modifier\":\"\"}\nPNG\nabc").unwrap();
        assert_eq!(img, b"PNG\nabc");
        assert!(token(&"0".repeat(64)).is_err());
        assert!(token(&"aA".repeat(32)).is_err());
        assert!(token(&"灯".repeat(22)).is_err());
        assert_eq!(token(&"12".repeat(32)), Ok([0x12; 32]));
    }
}
