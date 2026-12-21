use shijing_application::distribution::{self, Installation};
use shijing_domain::{Error, Result, distribution::decode};
use shijing_platform::{
    distribution::{Draft, Image},
    recover::Origin,
};
use std::{
    io::{self, BufRead},
    path::{Path, PathBuf},
};

struct Local {
    draft: Draft,
    restore: Option<(PathBuf, Origin)>,
}
impl Installation for Local {
    fn stage(&mut self) -> Result<usize> {
        self.draft.copy_all()
    }
    fn migrate(&mut self) -> Result<()> {
        if let Some((root, kind)) = &self.restore {
            crate::recovery::copy(&self.draft.app(), root, *kind)?;
        }
        Ok(())
    }
    fn recheck(&self, count: usize) -> Result<()> {
        self.draft.check(count)
    }
    fn activate(&mut self) -> Result<()> {
        self.draft.commit()
    }
}
pub fn manage() -> Result<()> {
    let mut lines = io::stdin().lock().lines();
    let mut field = || -> Result<String> {
        let value = lines
            .next()
            .ok_or(Error::InvalidInput)?
            .map_err(|_| Error::InvalidInput)?;
        if value.is_empty() || value.len() > 98_304 || value.chars().any(char::is_control) {
            return Err(Error::InvalidInput);
        }
        Ok(value)
    };
    let exe = std::env::current_exe().map_err(|_| Error::Blocked)?;
    let bin = exe.parent().ok_or(Error::Blocked)?;
    if !bin.file_name().is_some_and(|s| s == "Try")
        || std::env::current_dir().map_err(|_| Error::Blocked)? != bin
    {
        return Err(Error::Blocked);
    }
    let base = bin.parent().ok_or(Error::Blocked)?;
    let hash = decode(&field()?)?;
    let image = Image::read(base, hash, env!("CARGO_PKG_VERSION"))?;
    #[cfg(feature = "public-beta")]
    if image.version()
        != if cfg!(feature = "light-preview") {
            "1.0.0-beta.15.preview"
        } else if cfg!(feature = "light-edition") {
            "1.0.0-beta.15"
        } else if cfg!(feature = "smart-edition") {
            shijing_domain::distribution::SMART_VERSION
        } else {
            "1.0.0-beta.9"
        }
    {
        return Err(Error::Blocked);
    }
    let action = field()?;
    let path = field()?;
    let count = match &*action {
        "retire-confirmed" => {
            distribution::retire(&mut image.maintenance(Path::new(&path))?, true)?
        }
        "install" | "closed" | "backup" => {
            let restore = match &*action {
                "closed" => Some((PathBuf::from(field()?), Origin::ClosedLibrary)),
                "backup" => Some((PathBuf::from(field()?), Origin::Backup)),
                _ => None,
            };
            let mut slot = Local {
                draft: image.begin(
                    Path::new(&path),
                    restore.as_ref().map(|(dir, _)| dir.as_path()),
                )?,
                restore,
            };
            distribution::install(&mut slot)?
        }
        _ => return Err(Error::InvalidInput),
    };
    println!("OK {count}");
    Ok(())
}
