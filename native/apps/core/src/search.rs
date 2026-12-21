use shijing_application::{encoding::Compute, indexer::Resources, media::Media, smart::Smart};
use shijing_domain::{Error, Result};
use shijing_platform::{compute, library::WindowsSources};
use shijing_providers::{encoding, hybrid};
use shijing_sqlite::{Database, vectors::Vectors};
use std::{path::Path, sync::Arc};

/// The desktop passes only the current library's explicit decisions through
/// the parent pipe. Installed markers alone never opt in a light edition.
#[derive(Clone, Copy, Default)]
pub(super) struct Grant {
    pub search: bool,
    captions: bool,
    acceleration: bool,
}
pub(super) fn grant(route: &str, legacy: bool) -> Option<Grant> {
    let (captions, acceleration) = match route {
        "local-basic" => return Some(Grant::default()),
        "local" if legacy => (true, true),
        "local" => return Some(Grant::default()),
        "local-search" => (false, false),
        "local-caption" => (true, false),
        "local-gpu" => (false, true),
        "local-caption-gpu" => (true, true),
        _ => return None,
    };
    Some(Grant {
        search: true,
        captions,
        acceleration,
    })
}

fn configure(
    code: u64,
    encoder: &dyn shijing_application::encoding::EmbeddingProvider,
) -> Result<shijing_application::indexer::Configuration> {
    if cfg!(feature = "public-beta") && !matches!(code, 1 | 17 | 33 | 49) {
        return Err(Error::ProviderUnavailable);
    }
    encoding::configure(code, encoder)
}

pub(super) fn install(
    home: &Path,
    profile: &str,
    db: Arc<Database>,
    work: Arc<shijing_application::work::BulkWork>,
    grant: Grant,
) -> Result<Arc<Smart>> {
    let root = home.parent().ok_or(Error::Blocked)?;
    let scratch = root.join("Inference");
    let kit = Arc::new(if cfg!(feature = "public-beta") {
        compute::Kit::beta(scratch, grant.captions, grant.acceleration)?
    } else {
        compute::Kit::installed(scratch)?
    });
    if !kit.available() {
        return Err(Error::ProviderUnavailable);
    }
    let (file, guard) = compute::derived_path(root)?;
    let cache = Arc::new(Vectors::open(&file, profile, Box::new(guard))?);
    let hash = shijing_platform::digest;
    let encoder = Arc::new(encoding::Encoder::new(
        kit.clone(),
        hash,
        kit.query_recipe()?,
    ));
    let media = Arc::new(Media::new(
        db.clone(),
        Arc::new(WindowsSources),
        Arc::new(shijing_providers::embedded::Embedded),
        Arc::new(shijing_platform::imaging::Imaging),
    ));
    Ok(Smart::new(Resources {
        issue: shijing_platform::reference_id,
        png: shijing_providers::png::encode,
        queries: Arc::new(shijing_providers::query_worker::QueryWorker::new(
            encoder.clone(),
        )),
        work,
        db,
        media,
        cache,
        caption: Arc::new(shijing_providers::caption::Captioner {
            compute: kit.clone(),
            fingerprint: hash,
            backend: kit.label_recipe()?,
        }),
        compute: kit,
        encoder,
        fingerprint: hash,
        configure,
        create: hybrid::create,
        available: compute::building_allowed,
        progressive: cfg!(feature = "light-edition"),
    }))
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn light_routes_require_explicit_optional_roles() {
        assert!(!grant("local", false).unwrap().search);
        assert!(!grant("local-basic", false).unwrap().search);
        assert!(grant("unexpected", false).is_none());
        for (route, caption, gpu) in [
            ("local-search", false, false),
            ("local-caption", true, false),
            ("local-gpu", false, true),
            ("local-caption-gpu", true, true),
        ] {
            let selected = grant(route, false).unwrap();
            assert!(selected.search);
            assert_eq!((selected.captions, selected.acceleration), (caption, gpu));
        }
    }
}
