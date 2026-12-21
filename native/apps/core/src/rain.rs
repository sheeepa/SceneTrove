//! Self-contained synthetic fixture. These files exercise only the summary prefix, not UE loading.
use shijing_application::work::{JobStore, Outcome};
use shijing_application::{
    catalog::{CatalogCommit, Source},
    scan::SourceReader,
};
use shijing_domain::{AssetId, Error, Result, Revision, SourceId, catalog::Asset};
use shijing_platform::Tree;
use shijing_providers::{art, package, png};
use shijing_sqlite::Database;

fn now() -> Result<u64> {
    Ok(std::time::SystemTime::now()
        .duration_since(std::time::UNIX_EPOCH)
        .map_err(|_| Error::Storage)?
        .as_secs())
}
pub fn previews(d: &Database) -> Result<()> {
    while let Some(l) = d.claim(now()?)? {
        let index = ITEMS
            .iter()
            .position(|item| item.0 == l.asset.id.0)
            .ok_or(Error::Blocked)?;
        if index == 11 {
            d.finish(&l, now()?, Outcome::InvalidImage)?;
            continue;
        }
        let bytes = png::encode(360, 240, &art::preview(index)).ok_or(Error::Blocked)?;
        let valid = png::verified(&bytes).ok_or(Error::Blocked)?;
        d.finish(&l, now()?, Outcome::Thumbnail(valid))?;
    }
    Ok(())
}
use std::{fs, io::Write, path::Path};

pub const ITEMS: [(&str, &str, &str, Option<u32>); 12] = [
    ("a", "A  老式庭院路灯", "Lights", Some(2850)),
    ("b", "B  悬臂路灯", "Lights", Some(3000)),
    ("c", "C  三头路灯", "Lights", None),
    ("d", "D  候车雨棚", "Shelters", Some(3180)),
    ("h", "E  路灯灯头", "Parts", Some(530)),
    ("bench", "F  木质长椅", "Benches", Some(880)),
    ("sign", "G  禁行标志", "Signs", Some(2200)),
    ("signal", "H  交通信号灯", "Signals", Some(3260)),
    ("bin", "I  街角垃圾桶", "Bins", Some(960)),
    ("arrow", "J  指路牌", "Signs", Some(2440)),
    ("posts", "K  路桩组", "Barriers", Some(820)),
    ("unknown", "L  档案残片", "Review", None),
];

fn prefix(key: &str) -> Vec<u8> {
    let mut b = vec![0xc1, 0x83, 0x2a, 0x9e];
    let n = key.len() as i32 + 1;
    for x in [-8, 0, 522, 1010, 0, 0, 40 + n, n] {
        b.extend(x.to_le_bytes());
    }
    b.extend(key.as_bytes());
    b.push(0);
    b.extend(0i32.to_le_bytes());
    b
}

pub fn setup(home: &Path, d: &Database) -> Result<()> {
    let base = home.join("Synthetic");
    fs::create_dir(&base).map_err(|_| Error::Storage)?;
    for (id, folder, indices) in [
        ("old", "旧城", &[0, 2, 4, 5, 8, 11][..]),
        ("transit", "交通设施", &[1, 3, 6, 7, 9, 10][..]),
    ] {
        let path = base.join(folder);
        for &i in indices {
            let (key, _, dir, _) = ITEMS[i];
            let sub = path.join("Content/Street").join(dir);
            fs::create_dir_all(&sub).map_err(|_| Error::Storage)?;
            let mut f = fs::File::create_new(sub.join(format!("{key}.uasset")))
                .map_err(|_| Error::Storage)?;
            let bytes = if i == 11 {
                vec![0; 4]
            } else {
                prefix(&format!("/Game/Street/{dir}/{key}"))
            };
            f.write_all(&bytes).map_err(|_| Error::Storage)?;
        }
        let tree = Tree::within(&base, &path)?;
        let inspection = tree.inspect()?;
        let source = Source {
            id: SourceId(id.into()),
            identity: inspection.identity.clone(),
            boundary: inspection.boundary.clone(),
        };
        let mut assets = vec![];
        for &i in indices {
            let (key, name, dir, height) = ITEMS[i];
            let f = inspection
                .files
                .iter()
                .find(|x| x.key == format!("Content/Street/{dir}/{key}.uasset"))
                .ok_or(Error::Blocked)?;
            let known =
                package::summary(f).is_ok_and(|s| s.package == format!("/Game/Street/{dir}/{key}"));
            let (kind, form) = match i {
                _ if !known => ("unknown", "unknown"),
                3 => ("blueprint", "assembly"),
                4 => ("staticMesh", "part"),
                10 => ("staticMesh", "group"),
                _ => ("staticMesh", "whole"),
            };
            assets.push(Asset {
                id: AssetId(key.into()),
                source: source.id.clone(),
                key: f.key.clone(),
                name: name.into(),
                kind: kind.into(),
                form: form.into(),
                variant: None,
                components: (i == 3).then_some(12),
                height_mm: height,
                evidence: [f.identity.as_slice(), &f.digest].concat(),
                rev: Revision(1),
            });
        }
        if inspection != tree.inspect()? {
            return Err(Error::RevisionConflict);
        }
        d.enroll(&source, &assets)?;
        for a in &assets {
            d.queue(a)?;
        }
    }
    Ok(())
}

#[test]
fn truncated_and_unknown_do_not_infer_class() {
    use shijing_application::scan::FileFact;
    let header = prefix("/Game/Light");
    let mut f = FileFact {
        identity: vec![],
        size: header.len() as u64,
        key: "SM_test.uasset".into(),
        header,
        digest: [0; 32],
    };
    assert_eq!(package::summary(&f).unwrap().package, "/Game/Light");
    for _ in 0..f.size {
        f.header.pop();
        assert!(package::summary(&f).is_err());
    }
}
