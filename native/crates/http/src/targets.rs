use super::Api;
use serde::Deserialize;
use serde_json::{Value, json};
use shijing_application::targets::Card;
use shijing_domain::{Error, Result, target::Condition};
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Blank {}
fn view(card: Card) -> Value {
    let (state, reason) = match card.condition {
        Condition::Closed => ("closed", "未检测到编辑器。提交前将重新核对项目身份及占用。"),
        Condition::Editor => ("editor", "检测到编辑器或编译活动。关工程操作需要等待退出。"),
        Condition::Unknown => ("unknown", "未能核实编辑器状态，写入已关闭。"),
        Condition::Changed => (
            "changed",
            "工程、配置、目录或登记凭据有变化。请保留现场，另建隔离目标。",
        ),
        Condition::Overlap => ("overlap", "工程与资料来源重叠。请移出冲突链接后重新核对。"),
    };
    let mut out = json!({"targetId":card.id,"state":state,"reason":reason});
    if let Some(p) = card.project {
        let f = p.facts;
        out["descriptor"] = json!(p.descriptor);
        out["rehearsal"] = json!(p.rehearsal);
        out["identity"] = json!(p.identity);
        out["name"] = json!(f.name);
        out["engine"] = json!(format!("{}.{}", f.engine.0, f.engine.1));
        out["hash"] = json!(
            f.digest
                .iter()
                .map(|b| format!("{b:02x}"))
                .collect::<String>()
        );
        out["content"] = json!(f.content);
        out["modules"] = json!(f.modules);
        out["plugins"] = json!(f.plugins);
    }
    out
}
impl Api {
    pub(super) fn targets(&self, create: Option<(&[u8], &str)>) -> Result<Value> {
        let library = self.library.as_ref().ok_or(Error::CapabilityDenied)?;
        let targets = library.targets.as_ref().ok_or(Error::CapabilityDenied)?;
        if let Some((body, operation)) = create {
            serde_json::from_slice::<Blank>(body).map_err(|_| Error::InvalidInput)?;
            Ok(view(targets.create(operation)?))
        } else {
            Ok(json!({"targets":targets.list()?.into_iter().map(view).collect::<Vec<_>>() }))
        }
    }
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
struct InspectPair {
    target_id: String,
    handle: Option<String>,
}
impl Api {
    pub(super) fn pair(&self, body: &[u8]) -> Result<Value> {
        let link = self
            .library
            .as_ref()
            .and_then(|l| l.observer.as_ref())
            .ok_or(Error::CapabilityDenied)?;
        let request: InspectPair = serde_json::from_slice(body).map_err(|_| Error::InvalidInput)?;
        let id = request.target_id;
        if let Some(handle) = request.handle {
            let reply = link.request(
                &id,
                &handle,
                shijing_application::observer::Verb::Status,
                &[],
            )?;
            let e = reply.context.editor;
            Ok(
                json!({"targetId":id,"handle":handle,"pid":e.pid,"started":e.started.to_string(),"major":e.major}),
            )
        } else {
            let session = link.pair(&id)?;
            Ok(
                json!({"targetId":id,"handle":session.handle,"pid":session.pid,"started":session.started.to_string(),"major":1,"expires":session.expires.to_string()}),
            )
        }
    }
}
