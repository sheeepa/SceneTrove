use super::Api;
use serde::Deserialize;
use serde_json::{Value, json};
use shijing_application::delivery::{Action, Request};
use shijing_domain::{Error, Result};
#[derive(Deserialize)]
#[serde(tag = "kind", deny_unknown_fields, rename_all = "camelCase")]
enum Call {
    Status,
    Prepare {
        action: String,
    },
    Cancel {
        ticket: String,
    },
    Confirm {
        action: String,
        ticket: String,
        confirmed: bool,
    },
}
fn parse(s: &str) -> Result<Action> {
    match s {
        "publish" => Ok(Action::Publish),
        "undo" => Ok(Action::Undo),
        "repair" => Ok(Action::Repair),
        _ => Err(Error::InvalidInput),
    }
}
impl Api {
    pub(super) fn transfer(&self, body: &[u8], op: &str, id: &str, now: u64) -> Result<Value> {
        let service = self
            .library
            .as_ref()
            .and_then(|l| l.delivery.as_ref())
            .ok_or(Error::CapabilityDenied)?;
        let command: Call = serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?;
        let query = match &command {
            Call::Status if op.is_empty() => Request::Status,
            Call::Prepare { action } if op.is_empty() => Request::Prepare(parse(action)?),
            Call::Cancel { ticket } if op.is_empty() => Request::Cancel(ticket),
            Call::Confirm {
                action,
                ticket,
                confirmed: true,
            } if super::wire::identifier(op) => Request::Confirm(parse(action)?, ticket, op),
            _ => return Err(Error::InvalidInput),
        };
        let item = service.send(query, &self.channel.instance, id, now)?;
        let proof = item
            .proof
            .iter()
            .map(|b| format!("{b:02x}"))
            .collect::<String>();
        Ok(
            json!({"operation":item.op,"step":item.state.map(|s|format!("{s:?}")).unwrap_or_else(||"Ready".into()),
            "ticket":item.ticket,"action":item.action.map(|a|format!("{a:?}").to_ascii_lowercase()),
            "target":item.summary.target,"bytes":item.summary.bytes.to_string(),"names":item.summary.names,
            "added":item.summary.added,"reused":item.summary.retained,"proof":proof}),
        )
    }
}
