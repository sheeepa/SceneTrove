use super::*;

fn source(id: &str) -> Source {
    Source {
        id: SourceId(id.into()),
        identity: id.as_bytes().to_vec(),
        boundary: id.as_bytes().to_vec(),
    }
}
fn sample(s: &Source, id: &str, h: Option<u32>) -> Asset {
    Asset {
        id: AssetId(id.into()),
        source: s.id.clone(),
        name: "Lamp".into(),
        key: id.into(),
        kind: "staticMesh".into(),
        form: "whole".into(),
        variant: None,
        components: None,
        height_mm: h,
        evidence: vec![7],
        rev: Revision(1),
    }
}
fn temporary(name: &str) -> Database {
    let path = std::env::temp_dir().join(format!(
        "native-{name}-{}-{}.sqlite",
        std::process::id(),
        std::time::SystemTime::now()
            .duration_since(std::time::UNIX_EPOCH)
            .unwrap()
            .as_nanos()
    ));
    assert!(!path.exists());
    Database::open(&path, "test").unwrap()
}

#[test]
fn boundaries_and_rollback() {
    let d = temporary("scope");
    let a = source("a");
    let b = source("b");
    assert_eq!(d.state().unwrap().visible_count, 0);
    let one = sample(&a, "A", Some(2850));
    let two = sample(&a, "B", Some(3000));
    d.enroll(
        &a,
        &[
            two.clone(),
            one.clone(),
            sample(&a, "C", None),
            sample(&a, "D", Some(3001)),
        ],
    )
    .unwrap();
    let v = d.state().unwrap().version;
    assert_eq!(
        d.add(&[sample(&a, "E", Some(1)), one.clone()]),
        Err(Error::RevisionConflict)
    );
    assert_eq!(d.state().unwrap().version, v);
    assert_eq!(d.detail(&AssetId("E".into())), Err(Error::NotVisible));
    let mut peer = sample(&b, "A2", Some(2850));
    peer.key = one.key.clone();
    d.enroll(&b, std::slice::from_ref(&peer)).unwrap();
    let mut spec = ScopeSpec {
        max_height_mm: Some(3000),
        ..Default::default()
    };
    let snap = d.snapshot(&spec).unwrap();
    assert_eq!(snap.items, vec![one.clone(), peer.clone(), two.clone()]);
    assert_eq!(snap.unknown, 1);
    spec.sources.push(a.id.clone());
    assert_eq!(d.snapshot(&spec).unwrap().items.len(), 2);
    d.save_thumbnail(&one, b"one", "pinned").unwrap();
    d.save_thumbnail(&one, b"next", "showcase").unwrap();
    assert_eq!(d.thumbnail(&one.id, 1).unwrap(), b"one");
    assert!(d.thumbnail(&peer.id, 1).is_err());
    assert!(d.thumbnail(&one.id, 2).is_err());
    d.hide(&one.id).unwrap();
    assert_eq!(d.thumbnail(&one.id, 1), Err(Error::NotVisible));
    assert_eq!(d.detail(&one.id), Err(Error::NotVisible));
    d.set_state(&a.id, SourceState::Offline).unwrap();
    assert_eq!(d.detail(&two.id), Err(Error::NotVisible));
    assert_eq!(d.state().unwrap().visible_count, 1);
    assert_eq!(d.detail(&peer.id).unwrap(), peer);
    assert!(d.snapshot(&spec).unwrap().items.is_empty());
    d.set_state(&a.id, SourceState::Active).unwrap();
    assert_eq!(d.detail(&one.id), Err(Error::NotVisible));
    assert_eq!(d.changes(0).unwrap().through, 5);
}

#[test]
fn scene_upgrade_never_relabels_an_earlier_decision() {
    let mut cx = Connection::open_in_memory().unwrap();
    configure(&cx).unwrap();
    migrate(&mut cx, "prior", &STEPS[..16]).unwrap();
    cx.execute(
        "INSERT INTO scenes(id,revision,title,note) VALUES('old',11,'material','unchanged')",
        [],
    )
    .unwrap();
    migrate(&mut cx, "prior", STEPS).unwrap();
    migrate(&mut cx, "prior", STEPS).unwrap();
    let result: (u64, String, bool) = cx
        .query_row(
            "SELECT revision,note,project_file FROM scenes WHERE id='old'",
            [],
            |r| Ok((r.get(0)?, r.get(1)?, r.get(2)?)),
        )
        .unwrap();
    assert_eq!(result, (11, "unchanged".into(), false));
    assert!(cx.execute("UPDATE scenes SET project_file=2", []).is_err());
    assert_eq!(migrate(&mut cx, "prior", &STEPS[..16]), Err(Error::Blocked));
}
#[test]
fn failed_upgrade_keeps_schema_and_identity() {
    let mut cx = Connection::open_in_memory().unwrap();
    configure(&cx).unwrap();
    migrate(&mut cx, "demo", STEPS).unwrap();
    let mut steps = STEPS.to_vec();
    steps.push("CREATE TABLE attempted(x); SELECT * FROM missing;");
    assert_eq!(migrate(&mut cx, "demo", &steps), Err(Error::Storage));
    assert!(cx.prepare("SELECT * FROM attempted").is_err());
    migrate(&mut cx, "demo", STEPS).unwrap();
    assert_eq!(migrate(&mut cx, "other", STEPS), Err(Error::Blocked));
    cx.pragma_update(None, "user_version", 999).unwrap();
    assert_eq!(migrate(&mut cx, "demo", STEPS), Err(Error::Blocked));
}

#[test]
fn bounded_events_and_idle_expiry() {
    use shijing_application::browse::{Browse, Position};
    use std::sync::Arc;
    let d = Arc::new(temporary("events"));
    let a = source("src");
    d.enroll(&a, &[sample(&a, "id", None)]).unwrap();
    let b = Browse::new(d.clone(), "i".into());
    let page = b.open(&ScopeSpec::default(), 60, 10).unwrap();
    assert!(b.page(&page.list, Position::Start(0), 309).is_ok());
    assert!(matches!(
        b.page(&page.list, Position::Start(0), 609),
        Err(Error::ListExpired)
    ));
    d.write(|tx| {
        for _ in 0..1024 {
            changed(tx, false)?;
        }
        Ok(())
    })
    .unwrap();
    assert!(d.changes(0).unwrap().reset);
    let window = d.changes(1).unwrap();
    assert!(!window.reset);
    assert_eq!(window.changes.len(), 128);
    assert_eq!(window.through, 129);
}

#[test]
fn retry_intersection_and_generation() {
    use shijing_application::work::*;
    use shijing_domain::work::{Action, Eligibility};
    let d = temporary("jobs");
    for key in ["A", "B", "C"] {
        let s = source(key);
        let asset = sample(&s, key, None);
        d.enroll(&s, std::slice::from_ref(&asset)).unwrap();
        d.queue(&asset).unwrap();
        let l = d.claim(1).unwrap().unwrap();
        d.finish(&l, 2, Outcome::InvalidImage).unwrap();
    }
    d.set_state(&SourceId("B".into()), SourceState::Disabled)
        .unwrap();
    d.write(|tx| {
        tx.execute("UPDATE jobs SET component=0 WHERE asset_id='C'", [])
            .map_err(db)?;
        Ok(())
    })
    .unwrap();
    let failed = d.jobs().unwrap();
    assert_eq!(failures(&failed).get(&("A", "invalidImage")), Some(&1));
    assert_eq!(failed[1].eligibility, Eligibility::OutsideScope);
    assert_eq!(failed[2].eligibility, Eligibility::MissingComponent);
    assert_eq!(
        d.act(Action::Retry, &failed).unwrap(),
        vec![AssetId("A".into())]
    );
    assert_eq!(d.jobs().unwrap()[1..], failed[1..]);
    let late = d.claim(5).unwrap().unwrap();
    let current = d.claim(35).unwrap().unwrap();
    assert_eq!(
        d.finish(&late, 36, Outcome::Thumbnail(b"stale")),
        Err(Error::RevisionConflict)
    );
    assert!(d.thumbnail(&late.asset.id, 1).is_err());
    d.act(Action::Pause, &d.jobs().unwrap()).unwrap();
    assert_eq!(
        d.finish(&current, 37, Outcome::Thumbnail(b"cancelled")),
        Err(Error::RevisionConflict)
    );
    assert!(d.claim(38).unwrap().is_none());
    d.act(Action::Resume, &d.jobs().unwrap()).unwrap();
    let final_job = d.claim(39).unwrap().unwrap();
    d.finish(&final_job, 40, Outcome::Thumbnail(b"fresh"))
        .unwrap();
    assert_eq!(d.thumbnail(&late.asset.id, 1).unwrap(), b"fresh");
    assert_eq!(d.jobs().unwrap()[1..], failed[1..]);
    assert!(
        d.changes(0)
            .unwrap()
            .changes
            .iter()
            .any(|c| c.topic == "jobs")
    );
}

#[test]
fn transient_backoff_and_cancel() {
    use shijing_application::work::*;
    use shijing_domain::work::Action;
    let d = temporary("transient");
    let s = source("A");
    let a = sample(&s, "one", None);
    d.enroll(&s, std::slice::from_ref(&a)).unwrap();
    d.queue(&a).unwrap();
    for now in [0, 2, 6] {
        let lease = d.claim(now).unwrap().unwrap();
        d.finish(&lease, now, Outcome::Transient).unwrap();
        assert!(d.claim(now + 1).unwrap().is_none());
    }
    assert_eq!(d.jobs().unwrap()[0].state, "failed");
    d.act(Action::Retry, &d.jobs().unwrap()).unwrap();
    d.act(Action::Cancel, &d.jobs().unwrap()).unwrap();
    assert!(d.claim(40).unwrap().is_none());
}

#[test]
fn thumbnails_leave_an_interactive_reader() {
    let d = temporary("reserved");
    let a = source("a");
    let lamp = sample(&a, "lamp", None);
    d.enroll(&a, std::slice::from_ref(&lamp)).unwrap();
    d.save_thumbnail(&lamp, b"pixel", "synthetic").unwrap();
    let left = d.readers[1].lock().unwrap();
    let right = d.readers[2].lock().unwrap();
    assert_eq!(d.detail(&lamp.id).unwrap(), lamp);
    assert_eq!(d.thumbnail(&lamp.id, 1), Err(Error::Busy));
    drop(left);
    drop(right);
    assert_eq!(d.thumbnail(&lamp.id, 1).unwrap(), b"pixel");
}

#[test]
fn simultaneous_drafts_and_invisible_approvals() {
    use shijing_application::selection::Selection;
    use shijing_domain::selection::{Command, Edit, Entry, Scene};
    use std::sync::{Arc, Barrier};
    let d = Arc::new(temporary("selection"));
    let s = source("visible");
    let a = sample(&s, "a", None);
    let b = sample(&s, "b", None);
    d.enroll(&s, &[a.clone(), b.clone()]).unwrap();
    let logic = Arc::new(Selection::new(d.clone(), |_| Ok([0; 32])));
    let barrier = Arc::new(Barrier::new(2));
    let handles = [a.clone(), b.clone()].map(|asset| {
        let barrier = barrier.clone();
        let logic = logic.clone();
        std::thread::spawn(move || {
            barrier.wait();
            logic.change(
                &asset.id.0,
                &Command {
                    expected: 0,
                    edit: Edit::Basket(vec![asset.id.clone()]),
                },
            )
        })
    });
    let results = handles.map(|t| t.join().unwrap());
    assert_eq!(results.iter().filter(|r| r.is_ok()).count(), 1);
    assert!(results.contains(&Err(Error::RevisionConflict)));
    let entries = [a.clone(), b.clone()]
        .into_iter()
        .map(|x| Entry {
            id: format!("e{}", x.id.0),
            chosen: x.id == a.id,
            asset: Some(x.id),
            note: String::new(),
        })
        .collect();
    let draft = Command {
        expected: 0,
        edit: Edit::Save(Scene {
            project_file: false,
            id: "scene".into(),
            revision: 0,
            title: "Test".into(),
            note: "remember".into(),
            entries,
        }),
    };
    logic.change("save", &draft).unwrap();
    assert_eq!(logic.approved("scene", 0), Err(Error::RevisionConflict));
    d.hide(&b.id).unwrap();
    assert_eq!(logic.approved("scene", 1).unwrap(), vec![a.id.clone()]);
    d.hide(&a.id).unwrap();
    assert_eq!(logic.approved("scene", 1), Err(Error::Blocked));
    assert_eq!(logic.board().unwrap().scenes[0].note, "remember");
    assert!(logic.change("save", &draft).unwrap().approved.is_empty());
}

#[test]
fn projection_matches_visibility_through_page_edges() {
    let db = temporary("directories");
    let src = source("one");
    db.enroll(&src, &[]).unwrap();
    let mut start = 0;
    for target in [0, 1, 59, 60, 61, 511, 512, 513, 1041] {
        let additions = (start..target)
            .map(|i| {
                let mut a = sample(&src, &format!("id-{i}"), None);
                a.key = format!("Pack/测试{}/asset_{i}.uasset", i % 2);
                a
            })
            .collect::<Vec<_>>();
        if !additions.is_empty() {
            db.add(&additions).unwrap();
        }
        let roots = db.folders(None, "", true).unwrap();
        assert_eq!(roots.nodes.len(), usize::from(target > 0));
        assert_eq!(roots.nodes.iter().map(|n| n.count).sum::<usize>(), target);
        let part = db.folders(Some(&src.id), "Pack/", true).unwrap();
        assert_eq!(part.nodes.iter().map(|n| n.count).sum::<usize>(), target);
        for n in part.nodes {
            let matches = db
                .snapshot(&ScopeSpec {
                    sources: vec![src.id.clone()],
                    folder: n.path,
                    objects_only: true,
                    ..Default::default()
                })
                .unwrap();
            assert_eq!(matches.items.len(), n.count);
        }
        start = target;
    }
    db.hide(&AssetId("id-513".into())).unwrap();
    assert_eq!(db.folders(None, "", true).unwrap().nodes[0].count, 1040);
    db.set_state(&src.id, SourceState::Disabled).unwrap();
    assert!(db.folders(None, "", false).unwrap().nodes.is_empty());
}

#[test]
fn final_eol_only_is_not_a_schema_change() {
    let mut db = Connection::open_in_memory().unwrap();
    migrate(&mut db, "channel", STEPS).unwrap();
    let n = 15;
    let last = STEPS[n - 1];
    let previous = format!("{}\r\n", migration_body(last));
    db.execute(
        "UPDATE migrations SET script=? WHERE version=?",
        params![previous, n],
    )
    .unwrap();
    migrate(&mut db, "channel", STEPS).unwrap();
    let receipt: String = db
        .query_row("SELECT script FROM migrations WHERE version=?", [n], |r| {
            r.get(0)
        })
        .unwrap();
    assert_eq!(receipt, previous);
    for changed in [
        last.replace(' ', "  "),
        last.replace('\n', "\r\n"),
        migration_body(last).into(),
    ] {
        db.execute(
            "UPDATE migrations SET script=? WHERE version=?",
            params![changed, n],
        )
        .unwrap();
        assert_eq!(migrate(&mut db, "channel", STEPS), Err(Error::Blocked));
    }
}

#[test]
fn cached_projection_follows_scope_and_media() {
    let db = temporary("catalog-cache");
    let src = source("s");
    let first = sample(&src, "a", Some(3000));
    db.enroll(&src, std::slice::from_ref(&first)).unwrap();
    let query = ScopeSpec {
        max_height_mm: Some(3000),
        ..ScopeSpec::default()
    };
    let page = db.snapshot(&query).unwrap();
    assert_eq!(page.items[0].variant, None);
    db.cache_variants(&[b"shared".to_vec()], &page.items)
        .unwrap();
    assert_eq!(db.snapshot(&query).unwrap().items[0].variant, Some(0));
    assert_eq!(
        db.save_thumbnail(&first, b"stale", "pinned"),
        Err(Error::RevisionConflict)
    );
    let latest = db.detail(&first.id).unwrap();
    db.save_thumbnail(&latest, b"dedicated", "pinned").unwrap();
    assert_eq!(db.thumbnail(&first.id, 1).unwrap(), b"dedicated");
    assert_eq!(db.snapshot(&query).unwrap().items[0].variant, None);
    db.add(&[sample(&src, "b", Some(3001))]).unwrap();
    let bounded = db.snapshot(&query).unwrap();
    assert_eq!((bounded.items.len(), bounded.too_tall), (1, 1));
    db.hide(&first.id).unwrap();
    assert!(db.snapshot(&query).unwrap().items.is_empty());
    assert!(db.current_version().unwrap().scope > page.version.scope);
}

#[test]
fn shared_rows_keep_separate_orders_and_expire_on_scope_change() {
    use shijing_application::browse::{Browse, Position};
    use std::sync::Arc;
    let db = Arc::new(temporary("views"));
    let src = source("root");
    let a = sample(&src, "A", Some(2000));
    let b = sample(&src, "B", Some(3000));
    db.enroll(&src, &[a.clone(), b.clone()]).unwrap();
    let all = ScopeSpec::default();
    let one = ScopeSpec {
        max_height_mm: Some(2500),
        ..Default::default()
    };
    let first = db.view(&all).unwrap();
    let second = db.view(&one).unwrap();
    assert!(Arc::ptr_eq(&first.records, &second.records));
    assert_eq!(first.positions, vec![0, 1]);
    assert_eq!(second.positions, vec![0]);
    let browse = Browse::new(db.clone(), "test".into());
    let original = browse.open(&all, 1, 0).unwrap().list;
    for _ in 0..16 {
        assert_eq!(browse.open(&one, 1, 0).unwrap().total, 1);
    }
    assert_eq!(
        browse.page(&original, Position::Start(1), 1).unwrap().items,
        vec![b.clone()]
    );
    db.hide(&b.id).unwrap();
    assert_eq!(
        browse.page(&original, Position::Start(1), 2).err(),
        Some(Error::ScopeChanged)
    );
    assert_eq!(browse.locate(&original, "B", 2), Err(Error::ScopeChanged));
    let new = db.view(&all).unwrap();
    assert!(!Arc::ptr_eq(&first.records, &new.records));
    assert_eq!(new.materialize().items, vec![a]);
}

#[test]
fn folder_access_recovery_is_not_a_file_removal() {
    use shijing_application::{
        discovery::{Batch, Entry, ScanStore},
        health::HealthRead,
        library::Link,
    };
    use shijing_domain::library::Origin;
    let db = temporary("access");
    let one = source("one");
    db.enroll(&one, &[]).unwrap();
    let mut link = Link {
        id: one.id.clone(),
        origin: Origin {
            name: "pack".into(),
            chain: one.identity.clone(),
        },
        root: "unused".into(),
        layout: "loose".into(),
        state: "active".into(),
        revision: 1,
        phase: "ready".into(),
    };
    let available = |key: &str| Entry {
        key: key.into(),
        id: Some(AssetId(key.into())),
        size: 50,
        stamp: vec![9],
        problem: None,
    };
    let blocked = || Entry {
        key: "parts_01".into(),
        id: None,
        size: 0,
        stamp: vec![],
        problem: Some("unsafeFolder"),
    };
    let mut pass = |op: &str, entries: Vec<Entry>| {
        let state = db.begin(op, &link).unwrap();
        link.revision = state.revision;
        db.advance(
            &state,
            Batch {
                markers: vec![],
                artwork: vec![],
                folders: vec!["parts_01/".into()],
                entries,
                last: true,
            },
        )
        .unwrap()
    };
    let nested = "parts_01/inner/model.uasset";
    let other = "parts_01b/model.uasset";
    pass("a", vec![blocked()]);
    assert_eq!(db.health(&one.id).unwrap().2.skipped, 1);
    pass("b", vec![available(nested), available(other)]);
    let first = db.health(&one.id).unwrap().2;
    assert_eq!((first.visible, first.skipped, first.absent), (2, 0, 0));
    pass("c", vec![blocked()]);
    let hidden = db.health(&one.id).unwrap().2;
    assert_eq!((hidden.visible, hidden.absent), (0, 1));
    assert_eq!(hidden.reasons.get("blockedByFolder"), Some(&1));
    assert_eq!(db.detail(&AssetId(nested.into())), Err(Error::NotVisible));
    pass("d", vec![available(nested)]);
    let final_ = db.health(&one.id).unwrap().2;
    assert_eq!((final_.visible, final_.skipped, final_.absent), (1, 0, 1));
    assert!(db.detail(&AssetId(nested.into())).is_ok());
    assert_eq!(db.detail(&AssetId(other.into())), Err(Error::NotVisible));
}
#[test]
fn projected_index_facts_preserve_visibility_approximations_and_order() {
    use shijing_application::{
        indexer::Corpus,
        media::{EvidenceStore, GENERATOR},
        packages::{PARSER, PackageStore},
    };
    let db = temporary("projection");
    let s = source("only");
    let a = sample(&s, "a", Some(1000));
    let b = sample(&s, "b", None);
    db.enroll(&s, &[a.clone(), b.clone()]).unwrap();
    let version = db.current_version().unwrap();
    assert!(db.index_facts(std::slice::from_ref(&a), &version).is_err());
    db.write(|tx|{
       tx.execute("insert into derivations values('a',1,?1,?2,'embedded',?3)",params![a.evidence,GENERATOR,vec![7u8;32]]).unwrap();
       tx.execute("insert into derivations values('b',1,?1,?2,'noMatchingPreview',null)",params![b.evidence,GENERATOR]).unwrap();
       tx.execute("insert into packages values('a',1,?1,?2,'5',1,1,'raw',0,0,0,0,'mesh','StaticMesh',0,0,'matched','/Game/A','relative')",params![a.evidence,PARSER]).unwrap();
       tx.execute("insert into package_tags values('a','ApproxSize','10x20x100')",[]).unwrap();
       Ok(())
    }).unwrap();
    let rows = [b.clone(), a.clone()];
    let facts = db.index_facts(&rows, &version).unwrap();
    assert_eq!(facts.len(), 2);
    for (observed, row) in facts.iter().zip(&rows) {
        assert_eq!(observed.id, row.id);
        assert_eq!(observed.revision, row.rev);
        assert_eq!(
            observed.picture.map(|v| v.to_vec()),
            db.status(row).unwrap().1
        );
        assert_eq!(
            observed.axes,
            db.metadata(row)
                .unwrap()
                .map(|m| m.geometry().axes)
                .unwrap_or_default()
        );
    }
    assert_eq!(facts[1].axes, [Some(100), Some(200), Some(1000)]);
    assert!(db.index_facts(&vec![a.clone(); 65], &version).is_err());
    let mut altered = a.clone();
    altered.name.push('x');
    assert!(db.index_facts(&[altered], &version).is_err());
    db.write(|tx| {
        tx.execute("update packages set evidence=x'08' where asset_id='a'", [])
            .unwrap();
        Ok(())
    })
    .unwrap();
    assert_eq!(db.index_facts(&rows, &version).unwrap()[1].axes, [None; 3]);
    db.write(|tx| {
        tx.execute(
            "update derivations set png_digest=x'02' where asset_id='a'",
            [],
        )
        .unwrap();
        Ok(())
    })
    .unwrap();
    assert!(db.index_facts(&rows, &version).is_err());
    db.hide(&b.id).unwrap();
    assert!(db.index_facts(std::slice::from_ref(&b), &version).is_err());
    assert!(
        db.index_facts(&[b], &db.current_version().unwrap())
            .is_err()
    );
}

#[test]
fn scoped_selection_checks_revisions_and_rolls_back_the_entire_batch() {
    use shijing_application::selection::Selection;
    use shijing_domain::selection::{Annotation, Batch, Command, Edit, Shelf, Slot};
    use std::sync::Arc;
    let d = Arc::new(temporary("membership"));
    let s = source("studio");
    let a = sample(&s, "a", None);
    let b = sample(&s, "b", None);
    let c = sample(&s, "c", None);
    d.enroll(&s, &[a.clone(), b.clone(), c.clone()]).unwrap();
    let service = Selection::new(d.clone(), |_| Ok([0; 32]));
    let initial = service.board().unwrap();
    let scope = initial.scope;
    let catalog = initial.catalog;
    let slots = |ids: &[&str]| {
        ids.iter()
            .enumerate()
            .map(|(position, key)| Slot {
                asset: AssetId((*key).into()),
                position,
            })
            .collect()
    };
    let command = |expected, batch| Command {
        expected,
        edit: Edit::Apply {
            scope,
            catalog,
            batch,
        },
    };
    let append = |keys: &[&str]| {
        command(
            0,
            Batch::Members {
                shelf: Shelf::Basket,
                insert: true,
                members: slots(keys),
            },
        )
    };
    assert_eq!(
        service.change("bad", &append(&["a", "gone"])),
        Err(Error::NotVisible)
    );
    let view = service.board().unwrap();
    assert!(view.basket.is_empty());
    assert_eq!((view.basket_rev, view.seq), (0, initial.seq));
    assert_eq!(service.lookup("bad"), Err(Error::NotVisible));
    assert_eq!(
        service.change("duplicate", &append(&["a", "a"])),
        Err(Error::InvalidInput)
    );
    let edit = append(&["a", "b", "c"]);
    let receipt = service.change("basket", &edit).unwrap();
    assert_eq!(service.lookup("basket"), Ok(receipt.clone()));
    assert_eq!(service.change("basket", &edit), Ok(receipt.clone()));
    assert_eq!(
        service.change("another", &edit),
        Err(Error::RevisionConflict)
    );
    let note = |key: &str| Annotation {
        asset: AssetId(key.into()),
        note: Some("changed".into()),
        form: Some("part".into()),
    };
    assert_eq!(
        service.change(
            "partial",
            &command(0, Batch::Annotations(vec![note("a"), note("missing")]))
        ),
        Err(Error::NotVisible)
    );
    assert_eq!(d.detail(&a.id).unwrap().form, "whole");
    assert_eq!(service.board().unwrap().correction_rev, 0);
    let ok = command(0, Batch::Annotations(vec![note("a"), note("b")]));
    service.change("notes", &ok).unwrap();
    let latest = service.board().unwrap();
    assert_eq!(latest.correction_rev, 1);
    assert_eq!(latest.corrections.len(), 2);
    assert_eq!(latest.scope, scope + 1);
    assert_eq!(latest.catalog, catalog + 1);
    assert_eq!(
        service.change(
            "stale",
            &command(
                1,
                Batch::Members {
                    shelf: Shelf::Basket,
                    insert: false,
                    members: slots(&["a"])
                }
            )
        ),
        Err(Error::ScopeChanged)
    );
    d.hide(&b.id).unwrap();
    let clear = Command {
        expected: receipt.revision,
        edit: Edit::Basket(vec![]),
    };
    assert_eq!(service.change("unsafe-clear", &clear), Err(Error::Blocked));
    let protected = service.board().unwrap();
    assert_eq!(protected.unavailable, 1);
    assert_eq!(protected.basket, vec![a.id, c.id]);
    assert_eq!(protected.basket_rev, receipt.revision);
}

#[test]
fn validation_requests_revoke_late_results_and_quarantine_repeated_failures() {
    use shijing_application::extensions::Registry;
    use shijing_domain::extensions::{Change as Config, Check, Manifest, Request};
    let db = temporary("validators");
    let src = source("sandbox");
    let a = sample(&src, "item", Some(2000));
    db.enroll(&src, std::slice::from_ref(&a)).unwrap();
    let id = "studio.test";
    let m = Manifest {
        id: id.into(),
        publisher: "studio".into(),
        version: 1,
        minor: 0,
        rules: vec![Check {
            field: 2,
            low: 1,
            high: 1000,
            required: true,
        }],
        data: "bounded".into(),
        digest: [0; 32],
    };
    let edit = |i: u8, action: &str, expected: u64| {
        db.configure(
            &format!("change-{i}"),
            &[i; 32],
            &Config {
                id: id.into(),
                action: action.into(),
                expected,
                manifest: (action == "install").then(|| m.clone()),
            },
        )
        .unwrap()
    };
    let installed = edit(1, "install", 0);
    let first = edit(2, "enable", installed);
    let v = db.current_version().unwrap();
    let request = |i: u8, generation: u64| Request {
        operation: format!("test-{i}"),
        token: "t".into(),
        scope: v.scope,
        catalog: v.catalog,
        revision: a.rev.0,
        generation,
        values: [None; 7],
    };
    let sample = request(0, first);
    db.begin_check(id, &a, &sample).unwrap();
    let gone = edit(3, "disable", first);
    assert_eq!(
        db.end_check(id, &a, &sample, Ok(())),
        Err(Error::CapabilityDenied)
    );
    let second = edit(4, "enable", gone);
    for i in 1..=3 {
        let q = request(i, second);
        db.begin_check(id, &a, &q).unwrap();
        db.end_check(id, &a, &q, Err(Error::ProviderUnavailable))
            .unwrap();
    }
    let state = db.installed().unwrap().pop().unwrap();
    assert_eq!(state.failures, 3);
    assert!(!state.enabled);
    let third = edit(5, "enable", second);
    let q = request(4, third);
    db.begin_check(id, &a, &q).unwrap();
    db.set_state(&src.id, SourceState::Disabled).unwrap();
    assert_eq!(db.end_check(id, &a, &q, Ok(())), Err(Error::ScopeChanged));
}
