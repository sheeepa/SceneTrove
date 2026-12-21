use crate::{Error, Result, catalog::ScopeSpec};

/// A small, explicit filter grammar for the demo. Unsupported exclusions never silently widen a query.
pub fn describe(spec: &mut ScopeSpec) -> Result<()> {
    let raw = spec.name.replace([' ', '。'], "");
    let mut terms = raw.split([',', '，']);
    let mut subject = terms.next().unwrap_or_default();
    while let Some(prefix) = ["黑色", "老式", "复古", "深色", "白色"]
        .iter()
        .find(|p| subject.starts_with(**p))
    {
        subject = &subject[prefix.len()..];
    }
    if subject.is_empty() {
        return Err(Error::InvalidInput);
    }
    spec.name = subject.to_string();
    for term in terms {
        if term.is_empty() {
            continue;
        }
        if term.starts_with("不要单独") || term == "排除部件" {
            spec.exclude_parts = true;
            continue;
        }
        if term.starts_with("不要") || term.starts_with("排除") {
            spec.unknown_exclusion = true;
            continue;
        }
        let term = term.trim_start_matches("高度");
        let (number, strict) = if let Some(n) = term.strip_prefix("不超过") {
            (n, false)
        } else if let Some(n) = term.strip_prefix("低于") {
            (n, true)
        } else {
            return Err(Error::InvalidInput);
        };
        let value = number.strip_suffix('米').ok_or(Error::InvalidInput)?;
        let (m, frac) = value.split_once('.').unwrap_or((value, ""));
        if m.is_empty() || frac.len() > 3 || !value.chars().all(|c| c.is_ascii_digit() || c == '.')
        {
            return Err(Error::InvalidInput);
        }
        let mm = format!("{m}{frac:0<3}")
            .parse::<u32>()
            .map_err(|_| Error::InvalidInput)?;
        if mm == 0 {
            return Err(Error::InvalidInput);
        }
        let limit = if strict { mm - 1 } else { mm };
        spec.max_height_mm = Some(spec.max_height_mm.map_or(limit, |old| old.min(limit)));
    }
    Ok(())
}
