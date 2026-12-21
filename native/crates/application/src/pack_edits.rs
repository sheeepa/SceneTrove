//! A pack edit only changes local presentation and processing permissions.
use shijing_domain::{Error, Result, SourceId, catalog::directory_key};

#[derive(Debug, Clone)]
pub struct Rule {
    pub action: String,
    pub path: String,
    pub value: String,
    pub anchor: Vec<u8>,
    pub peer: Vec<u8>,
}

pub struct Panel {
    pub source: SourceId,
    pub revision: u64,
    pub catalog: u64,
    pub watch: bool,
    pub can_undo: bool,
    pub folders: Vec<String>,
    pub rules: Vec<Rule>,
    pub missing: Vec<String>,
}

pub struct Request {
    pub source: SourceId,
    pub revision: u64,
    pub catalog: u64,
    pub action: String,
    pub path: String,
    pub value: String,
}

#[derive(Debug)]
pub struct Effect {
    pub before: u64,
    pub after: u64,
    pub affected: u64,
    pub plans: u64,
    pub recheck: bool,
}

impl Request {
    pub fn validate(&self) -> Result<()> {
        let dir = |path: &str| {
            path.is_empty()
                || (directory_key(path)
                    && path.len() <= 4096
                    && !path.chars().any(char::is_control))
        };
        if !dir(&self.path)
            || !match self.action.as_str() {
                "single" | "automatic" | "watch" | "manual" | "undo" => {
                    self.path.is_empty() && self.value.is_empty()
                }
                "pause" | "resume" | "show" | "hide" => self.value.is_empty(),
                "exclude" | "restore" | "split" => self.value.is_empty() && !self.path.is_empty(),
                "root" => self.value.is_empty(),
                "merge" => dir(&self.value) && self.path != self.value,
                "rename" => {
                    !self.value.trim().is_empty()
                        && self.value.chars().count() <= 80
                        && !self.value.chars().any(char::is_control)
                        && !self.value.contains(['/', '\\'])
                }
                "type" => matches!(
                    self.value.as_str(),
                    "" | "environment"
                        | "models"
                        | "materials"
                        | "textures"
                        | "animation"
                        | "mixed"
                ),
                _ => false,
            }
        {
            return Err(Error::InvalidInput);
        }
        Ok(())
    }
}

pub trait Management: Send + Sync {
    fn panel(&self, source: &SourceId) -> Result<Panel>;
    fn change(&self, req: &Request, op: &str, body: &[u8], preview: bool) -> Result<Effect>;
}

#[derive(Default, Clone, Debug)]
pub struct Limits {
    pub watch: bool,
    pub branches: std::collections::BTreeSet<String>,
    pub held: Vec<String>,
    pub excluded: Vec<String>,
}
impl Limits {
    pub fn skips(&self, key: &str) -> bool {
        if let Some((top, _)) = key.split_once('/')
            && !self.branches.is_empty()
            && !self.branches.contains(&top.to_lowercase())
        {
            return true;
        }
        self.held
            .iter()
            .chain(&self.excluded)
            .any(|f| key.starts_with(f))
    }
}
