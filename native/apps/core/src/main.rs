#![forbid(unsafe_code)]
mod distribution;
mod profile;
mod rain;
mod recovery;
mod search;
use shijing_application::catalog::{CatalogCommit, CatalogRead, Source};
use shijing_domain::{AssetId, Revision, SourceId, catalog::Asset};
use shijing_http::{Channel, router};
use shijing_sqlite::Database;
use std::{
    io::{self, BufRead},
    sync::Arc,
};
use tokio::{net::TcpListener, sync::oneshot};

fn numbered(n: usize) -> Asset {
    let name = format!("SM_{n:03}");
    Asset {
        id: AssetId(name.clone()),
        source: SourceId("src-a".into()),
        key: name.clone(),
        name,
        kind: "staticMesh".into(),
        form: "whole".into(),
        variant: None,
        components: None,
        height_mm: Some(2850),
        evidence: vec![1],
        rev: Revision(1),
    }
}
fn seed(d: &Database, mode: &str) -> bool {
    if d.state().is_ok_and(|s| s.version.catalog != 0) {
        return true;
    }
    let source = Source {
        id: SourceId("src-a".into()),
        identity: vec![1],
        boundary: vec![1],
    };
    let assets = match mode {
        "empty" => return true,
        "scale" | "capacity" => {
            let count = if mode == "capacity" { 100_000 } else { 10_000 };
            let assets = (0..count)
                .map(|n| Asset {
                    name: format!("SM_{n:05}"),
                    key: format!("City/Group{}/{n}", n % 10),
                    ..numbered(n)
                })
                .collect::<Vec<_>>();
            let images = (0..11)
                .map(|i| {
                    shijing_providers::png::encode(360, 240, &shijing_providers::art::preview(i))
                        .unwrap()
                })
                .collect::<Vec<_>>();
            return d
                .enroll(&source, &assets)
                .and_then(|_| d.cache_variants(&images, &assets))
                .is_ok();
        }
        "hundred" => (1..=100).map(numbered).collect::<Vec<_>>(),
        "lights" => ["A", "B", "C"]
            .iter()
            .enumerate()
            .map(|(i, name)| Asset {
                id: AssetId(name.to_lowercase()),
                name: name.to_string(),
                height_mm: [Some(2850), Some(3000), None][i],
                rev: Revision(7),
                ..numbered(i)
            })
            .collect(),
        _ => return false,
    };
    d.enroll(&source, &assets).is_ok()
}
fn controls(d: Arc<Database>, fixture: bool, done: oneshot::Sender<()>) {
    for line in io::stdin()
        .lock()
        .lines()
        .map_while(std::result::Result::ok)
    {
        match line.as_str() {
            "insert" if fixture => {
                let _ = d.add(&[numbered(0)]);
            }
            "hide" if fixture => {
                let _ = d.hide(&numbered(1).id);
            }
            _ => break,
        }
    }
    let _ = done.send(());
}
#[tokio::main(flavor = "current_thread")]
async fn main() -> io::Result<()> {
    let args = std::env::args_os().skip(1).collect::<Vec<_>>();
    if args.len() == 1 && args[0] == "--validation-worker" {
        return shijing_providers::extensions::serve(io::stdin().lock(), io::stdout().lock())
            .map_err(|_| io::ErrorKind::InvalidData.into());
    }
    if args.len() == 1 && args[0] == "--maintain-image" {
        return distribution::manage().map_err(|e| io::Error::other(format!("{e:?}")));
    }
    if args.len() == 1 && args[0] == "--recover-library" {
        return recovery::restore().map_err(|e| io::Error::other(format!("{e:?}")));
    }
    if !args.is_empty() {
        return Err(io::ErrorKind::InvalidInput.into());
    }
    // Bootstrap through the parent-owned anonymous pipe. No credentials in arguments or files.
    let mut input = String::new();
    io::stdin().read_line(&mut input)?;
    let fields = input.split_whitespace().collect::<Vec<_>>();
    let [profile, instance, key, mode] = fields.as_slice() else {
        return Err(io::ErrorKind::InvalidInput.into());
    };
    // Basic mode keeps the same local database and ACLs, without discovering or
    // starting any model provider, even when a previous installation exists.
    let (mode, grant) = if cfg!(feature = "public-beta") {
        let grant = search::grant(mode, !cfg!(feature = "light-edition"))
            .ok_or(io::ErrorKind::InvalidInput)?;
        (&"local", grant)
    } else {
        (mode, search::Grant::default())
    };
    if ![profile, instance, key]
        .iter()
        .all(|v| v.bytes().all(|b| b.is_ascii_hexdigit()))
        || profile.len() != 32
        || instance.len() != 32
        || key.len() != 64
        || !matches!(
            *mode,
            "empty" | "hundred" | "lights" | "rain" | "scale" | "capacity" | "local"
        )
    {
        return Err(io::ErrorKind::InvalidInput.into());
    }
    let home = std::env::current_dir()?;
    let local = *mode == "local";
    let (directory, filename) = if local {
        ("NativeLibrary", "library.sqlite")
    } else {
        ("NativeTrial", "trial.sqlite")
    };
    if home.file_name().and_then(|v| v.to_str()) != Some(directory) {
        return Err(io::ErrorKind::PermissionDenied.into());
    }
    let _guard = shijing_platform::profile_guard(&home, local)
        .map_err(|_| io::Error::other("channel unavailable"))?;
    if local {
        shijing_platform::recover::check_activation(
            home.parent().ok_or(io::ErrorKind::PermissionDenied)?,
            profile,
        )
        .map_err(|_| io::Error::other("unverified recovery"))?;
    }
    let d = Arc::new(
        Database::open(
            &home.join(filename),
            &if local {
                format!("library-{profile}")
            } else {
                profile.to_string()
            },
        )
        .map_err(|_| io::Error::other("profile blocked"))?,
    );
    if local {
        d.recover_passes()
            .map_err(|_| io::Error::other("interrupted pass"))?;
    }
    if *mode == "rain" && d.state().is_ok_and(|s| s.version.catalog == 0) {
        rain::setup(&home, &d).map_err(|_| io::Error::other("sample generation failed"))?;
    } else if !local && !seed(&d, mode) {
        return Err(io::Error::other("fixture unavailable"));
    }
    if *mode == "rain" {
        if !d
            .state()
            .is_ok_and(|s| s.source_count == 2 && s.visible_count == 12)
        {
            return Err(io::Error::other("incomplete trial"));
        }
        rain::previews(&d).map_err(|_| io::Error::other("previews"))?;
    }
    let listener = TcpListener::bind(("127.0.0.1", 0)).await?;
    let port = listener.local_addr()?.port();
    let channel = Channel {
        profile: profile.to_string(),
        instance: instance.to_string(),
        key: key.to_string(),
        port,
    };
    let bulk = Arc::new(shijing_application::work::BulkWork::default());
    let smart = if local && (!cfg!(feature = "public-beta") || grant.search) {
        search::install(&home, profile, d.clone(), bulk.clone(), grant).ok()
    } else {
        None
    };
    let app = router(
        channel,
        d.clone(),
        d.clone(),
        shijing_application::selection::Selection::new(d.clone(), shijing_platform::digest),
        if let Some(provider) = smart.clone() {
            provider
        } else if *mode == "rain" {
            Arc::new(shijing_providers::rank::FixtureRank)
        } else {
            Arc::new(shijing_application::rank::Offline)
        },
        if local {
            None
        } else {
            Some(Arc::new(shijing_providers::plan::Demonstration))
        },
        local.then(|| {
            let reader = Arc::new(shijing_platform::library::WindowsSources);
            let mut library = shijing_application::library::Library::new(reader.clone(), d.clone());
            library.smart = smart;
            // No registry, editor, shipment planner or import adapter for public libraries.
            #[cfg(not(feature = "public-beta"))]
            if let Some(base) = home.parent() {
                let registry = Arc::new(shijing_platform::targets::Registry::new(
                    base.to_owned(),
                    profile.to_string(),
                ));
                let targets = Arc::new(shijing_application::targets::Targets::new(
                    registry.clone(),
                    d.clone(),
                ));
                let link = Arc::new(shijing_application::observer::Observer::new(
                    targets.clone(),
                    registry.clone(),
                    instance.to_string(),
                    shijing_platform::inbox::now,
                ));
                library.observer = Some(link.clone());
                library.imports = Some(Arc::new(shijing_application::imports::Imports::new(
                    Arc::new(shijing_sqlite::history::ImportHistory(d.clone())),
                    registry.clone(),
                    instance.to_string(),
                    shijing_platform::inbox::now,
                )));
                library.shipments = Some(Arc::new(shijing_application::shipment::Planner {
                    targets: targets.clone(),
                    hash: shijing_platform::digest,
                    checks: shijing_application::verification::Checks::new(
                        bulk.clone(),
                        targets.clone(),
                        registry,
                        link,
                        shijing_platform::digest,
                        shijing_platform::inbox::now,
                    ),
                    gate: shijing_application::qualification::Gate {
                        installation: Arc::new(shijing_platform::engine::Installed),
                        disk: reader.clone(),
                        parser: Arc::new(shijing_providers::tables::Tables),
                    },
                }));
                library.targets = Some(targets);
            }
            library.projects = Some(shijing_application::inspection::ReadOnly::new(
                d.clone(),
                reader.clone(),
                reader.clone(),
            ));
            library.scanner = Some(shijing_application::discovery::Scanner::new(
                d.clone(),
                reader,
                d.clone(),
            ));
            library.packages = Some(
                shijing_application::packages::Packages::new(
                    d.clone(),
                    Arc::new(shijing_platform::library::WindowsSources),
                    Arc::new(shijing_providers::tables::Tables),
                )
                .with_reader(shijing_application::formats::Host {
                    reader: Arc::new(shijing_providers::exchange::Local),
                    decoder: Arc::new(shijing_platform::imaging::Imaging),
                }),
            );
            library.management = Some(d.clone());
            library.covers = Some(shijing_application::packs::Covers::new(
                d.clone(),
                Arc::new(shijing_platform::library::WindowsSources),
                Arc::new(shijing_providers::cover::Panels),
                Arc::new(shijing_platform::imaging::Imaging),
            ));
            library.extensions = Some(shijing_application::extensions::Host::new(
                d.clone(),
                Arc::new(shijing_providers::extensions::Codec(
                    shijing_platform::digest,
                )),
                Arc::new(shijing_platform::extensions::Local),
                Arc::new(shijing_platform::library::WindowsSources),
            ));
            if let Some(base) = home.parent() {
                library.workshop = Some(shijing_application::workshop::Bench::new(
                    d.clone(),
                    Arc::new(shijing_platform::workshop::Sandbox(base.to_owned())),
                    Arc::new(shijing_providers::processing::Composer(
                        shijing_platform::digest,
                    )),
                    Arc::new(shijing_platform::imaging::Imaging),
                    bulk.clone(),
                    shijing_platform::inbox::now,
                ));
            }
            library.studio = Some(shijing_application::production::Studio {
                store: d.clone(),
                disk: Arc::new(shijing_platform::library::WindowsSources),
                normalize: shijing_platform::normalize,
            });
            library.curation = Some(shijing_application::relations::Curation::new(
                d.clone(),
                Arc::new(shijing_platform::library::WindowsSources),
                shijing_platform::digest,
            ));
            library.ledger = Some(shijing_application::provenance::Ledger {
                store: d.clone(),
                fingerprint: shijing_platform::digest,
            });
            library.health = Some(d.clone());
            library.media = Some(shijing_application::media::Media::new(
                d.clone(),
                Arc::new(shijing_platform::library::WindowsSources),
                Arc::new(shijing_providers::embedded::Embedded),
                Arc::new(shijing_platform::imaging::Imaging),
            ));
            library.care = Some(shijing_application::care::Care {
                backup: Box::new(profile::LocalBackup {
                    home: home.clone(),
                    profile: profile.to_string(),
                    db: d.clone(),
                    serial: std::sync::Mutex::new(()),
                }),
                states: d.clone(),
                presence: Box::new(shijing_platform::library::WindowsSources),
            });
            Arc::new(library)
        }),
    );
    let (tx, rx) = oneshot::channel();
    let fixture = *mode == "hundred";
    std::thread::spawn(move || controls(d, fixture, tx));
    println!("{port}");
    shijing_http::serve_until(listener, app, rx).await
}
