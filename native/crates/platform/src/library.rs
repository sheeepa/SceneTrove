//! Metadata-only preview of the directory the user actually chose.
use super::*;
use shijing_application::library::{Boundary, SourceProbe};
use shijing_domain::library::Origin;

pub struct WindowsSources;
pub(super) fn chain_id(chain: &[File]) -> Result<Vec<u8>> {
    let mut identity = Vec::new();
    for handle in chain {
        identity.extend(win::identity(handle)?);
    }
    Ok(identity)
}

pub(super) fn skip_folder(name: &str) -> bool {
    matches!(
        name.to_ascii_lowercase().as_str(),
        ".git" | ".vs" | "saved" | "deriveddatacache" | "intermediate" | "binaries"
    )
}
fn executable(name: &str) -> bool {
    name.rsplit_once('.').is_some_and(|(_, ext)| {
        matches!(
            ext.to_ascii_lowercase().as_str(),
            "exe" | "dll" | "ps1" | "py" | "bat" | "cmd" | "msi" | "vbs" | "js" | "lua"
        )
    })
}

impl SourceProbe for WindowsSources {
    fn boundary(&self, path: &str) -> Result<Boundary> {
        if path.is_empty()
            || path.encode_utf16().count() > 32760
            || path.chars().any(char::is_control)
        {
            return Err(Error::InvalidInput);
        }
        let root = Path::new(path);
        let handles = pin(root)?;
        let name = root
            .file_name()
            .and_then(|n| n.to_str())
            .ok_or(Error::InvalidInput)?
            .to_string();
        let mut chosen = Boundary {
            root: root.to_str().ok_or(Error::InvalidInput)?.to_owned(),
            origin: Origin {
                chain: chain_id(&handles)?,
                name,
            },
            layout: String::new(),
            nested: 0,
            ignored: 0,
            descriptor_count: 0,
            loose: 0,
        };
        let mut content = false;
        let mut plugin = false;
        for result in fs::read_dir(root).map_err(|_| Error::Blocked)? {
            let Ok(entry) = result else {
                chosen.ignored += 1;
                continue;
            };
            let Ok(n) = entry.file_name().into_string() else {
                chosen.ignored += 1;
                continue;
            };
            let Ok(info) = entry.metadata() else {
                chosen.ignored += 1;
                continue;
            };
            if info.file_attributes() & 0x441400 != 0
                || executable(&n)
                || (info.is_dir() && skip_folder(&n))
            {
                chosen.ignored += 1;
            } else if info.is_dir() {
                if n.eq_ignore_ascii_case("Content") {
                    content = true;
                }
                chosen.nested += 1;
            } else if n.to_lowercase().ends_with(".uproject")
                || n.to_lowercase().ends_with(".uplugin")
            {
                plugin |= n.to_lowercase().ends_with(".uplugin");
                chosen.descriptor_count += 1;
            } else if shijing_domain::representation::Format::candidate(&n)
                .is_some_and(shijing_domain::representation::Format::enabled)
            {
                chosen.loose += 1;
            }
        }
        chosen.layout = if chosen.descriptor_count > 1 {
            "ambiguous"
        } else if chosen.descriptor_count == 1 && content {
            if plugin { "plugin" } else { "project" }
        } else if chosen.origin.name.eq_ignore_ascii_case("Content") {
            "content"
        } else if content {
            "container"
        } else {
            "loose"
        }
        .into();
        Ok(chosen)
    }
}
