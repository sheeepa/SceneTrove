use crate::selection::Selection;
use shijing_domain::{
    AssetId, Error, Result,
    transfer::{self, Input, Reason},
};

pub struct Estimate {
    pub status: &'static str,
    pub message: String,
    pub facts: Vec<String>,
}
pub trait ProjectReview: Send + Sync {
    fn input(&self, approved: &[AssetId], scene: &str, revision: u64) -> Result<Input>;
}
pub struct Preview {
    pub approved: Vec<AssetId>,
    pub estimate: Estimate,
}

pub fn preflight(
    selection: &Selection,
    plan: &dyn ProjectReview,
    scene: &str,
    rev: u64,
    target: &str,
) -> Result<Preview> {
    if target != "NightStreet" {
        return Err(Error::InvalidInput);
    }
    let approved = selection.approved(scene, rev)?;
    let input = plan.input(&approved, scene, rev)?;
    if input.target.identity != target
        || input.scene != scene
        || input.revision != rev
        || input.sources.iter().map(|g| &g.asset).ne(approved.iter())
    {
        return Err(Error::RevisionConflict);
    }
    let estimate = estimate(input);
    if selection.approved(scene, rev)? != approved {
        return Err(Error::RevisionConflict);
    }
    Ok(Preview { approved, estimate })
}
const MIB: u64 = 1024 * 1024;
pub fn estimate(input: Input) -> Estimate {
    let checked = match transfer::check(input) {
        Err(issue) => {
            let conflict = issue.reason == Reason::Conflict;
            let note = if conflict {
                "主文件或附属内容与目标或同批包不同，保留原件。"
            } else {
                "引用或类型证据不完整，未计算总量。"
            };
            return Estimate {
                status: if conflict { "conflict" } else { "blocked" },
                message: if conflict {
                    "发现路径冲突 · 已停止".into()
                } else {
                    "缺少完整证据 · 已停止".into()
                },
                facts: vec![
                    issue.chain.join(" → "),
                    note.into(),
                    format!("核对项  {:?}", issue.reason),
                ],
            };
        }
        Ok(p) => p,
    };
    let mut facts = vec![];
    for (owners, size) in &checked.costs {
        let names = owners
            .iter()
            .map(|a| a.0.to_uppercase())
            .collect::<Vec<_>>()
            .join("、");
        facts.push(format!(
            "{names} {} {} MiB",
            if owners.len() > 1 {
                "共享，仅计一次"
            } else {
                "独有"
            },
            size / MIB
        ));
    }
    facts.push(format!(
        "预计新增 {} 个文件，复用 {} 个包。",
        checked.files(),
        checked.reused().len()
    ));
    for reason in checked.validation() {
        facts.push(format!("待验证   {reason}"));
    }
    if let Some(path) = checked.traces.values().max_by_key(|c| c.len()) {
        facts.push(
            path.iter()
                .filter_map(|s| s.rsplit('/').next())
                .collect::<Vec<_>>()
                .join(" → "),
        );
    }
    let status = if checked.validation().is_empty() {
        "preview"
    } else {
        "needsValidation"
    };
    Estimate {
        status,
        message: format!(
            "预计新增 {} MiB · {}",
            checked.bytes() / MIB,
            if status == "preview" {
                "仅供预查"
            } else {
                "仍需验证"
            }
        ),
        facts,
    }
}
