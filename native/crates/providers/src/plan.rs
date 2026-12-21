use shijing_application::plan::ProjectReview;
use shijing_domain::{AssetId, Result, transfer::*};
use std::collections::BTreeMap;

pub struct Demonstration;
const MIB: u64 = 1024 * 1024;
fn key(name: &str) -> String {
    format!("/Game/Street/{name}")
}
fn part(amount: u64, tag: u8) -> Part {
    Part {
        bytes: amount * MIB,
        digest: [tag; 32],
    }
}
fn package(name: &str, amount: u64, tag: u8, class: Class, references: &[&str]) -> Package {
    Package {
        tag: key(name),
        class,
        parts: BTreeMap::from([("uasset".into(), part(amount, tag))]),
        complete: true,
        edges: references.iter().map(|s| (Edge::Hard, key(s))).collect(),
        modules: vec!["Engine".into()],
        engine: (5, 9),
    }
}
fn graph(id: &AssetId) -> SourceGraph {
    let mut packages = vec![
        package("T_Shared", 16, 11, Class::Texture, &[]),
        package("M_Base", 1, 12, Class::Material, &[]),
        package("T_Wet", 1, 13, Class::Texture, &[]),
        package("T_Rough", 1, 14, Class::Texture, &[]),
    ];
    let entry = match id.0.as_str() {
        "a" => {
            packages.push(package(
                "SM_LampA",
                8,
                1,
                Class::StaticMesh,
                &["T_LampMask"],
            ));
            packages.push(package("T_LampMask", 2, 2, Class::Texture, &[]));
            "SM_LampA"
        }
        "b" => {
            let mut lamp = package(
                "SM_LampB",
                8,
                3,
                Class::StaticMesh,
                &["M_Black", "T_Shared", "M_Base", "T_Wet"],
            );
            lamp.parts.insert("uexp".into(), part(4, 4));
            packages.push(lamp);
            packages.push(package(
                "M_Black",
                4,
                5,
                Class::Material,
                &["T_Lamp", "T_LampNormal"],
            ));
            packages.push(package("T_Lamp", 4, 6, Class::Texture, &[]));
            packages.push(package("T_LampNormal", 4, 7, Class::Texture, &[]));
            "SM_LampB"
        }
        "d" => {
            let mut shelter = package(
                "BP_Stop",
                12,
                16,
                Class::Actor {
                    generated: key("BP_Stop.BP_Stop_C"),
                    parent: None,
                    base: "Actor".into(),
                },
                &[
                    "MI_Roof",
                    "T_Shared",
                    "SM_Glass",
                    "SM_Pillar",
                    "SM_Rail",
                    "M_Base",
                    "T_Rough",
                ],
            );
            shelter.parts.insert("ubulk".into(), part(2, 17));
            packages.push(shelter);
            packages.push(package("MI_Roof", 7, 18, Class::Material, &["M_Roof"]));
            packages.push(package("M_Roof", 7, 19, Class::Material, &["T_Roof"]));
            packages.push(package("T_Roof", 7, 20, Class::Texture, &[]));
            for (i, k) in ["SM_Glass", "SM_Pillar", "SM_Rail"].iter().enumerate() {
                packages.push(package(k, 7, 21 + i as u8, Class::StaticMesh, &[]));
            }
            "BP_Stop"
        }
        _ => "Unverified",
    };
    SourceGraph {
        identity: if id.0 == "a" { "old" } else { "transit" }.into(),
        revision: 1,
        asset: id.clone(),
        entry: key(entry),
        packages: packages.into_iter().map(|p| (p.tag.clone(), p)).collect(),
    }
}
impl ProjectReview for Demonstration {
    fn input(&self, approved: &[AssetId], scene: &str, revision: u64) -> Result<Input> {
        let existing = [
            ("M_Base", 12),
            ("T_Wet", 13),
            ("T_Rough", 14),
            ("T_LampMask", 99),
        ]
        .into_iter()
        .map(|(k, v)| (key(k), BTreeMap::from([("uasset".into(), part(1, v))])))
        .collect();
        Ok(Input {
            target: Target {
                identity: "NightStreet".into(),
                descriptor: [9; 32],
                engine: (5, 9),
                content_id: "synthetic".into(),
                closed: true,
                existing,
            },
            sources: approved.iter().map(graph).collect(),
            scene: scene.into(),
            revision,
        })
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use shijing_application::plan::estimate;
    use shijing_domain::Error;
    fn inputs(keys: &[&str]) -> Input {
        Demonstration
            .input(
                &keys
                    .iter()
                    .map(|s| AssetId(s.to_string()))
                    .collect::<Vec<_>>(),
                "rain",
                2,
            )
            .unwrap()
    }
    fn entry(i: &mut Input) -> &mut Package {
        let g = &mut i.sources[0];
        g.packages.get_mut(&g.entry).unwrap()
    }
    fn rejected(i: Input, why: Reason) {
        assert_eq!(check(i).err().unwrap().reason, why);
    }
    #[test]
    fn a_static_cost_does_not_establish_the_target_is_closed() {
        let mut x = inputs(&["b", "d"]);
        x.target.closed = false;
        let cost = shijing_domain::transfer::inspect(x.clone()).unwrap();
        assert_eq!(
            (cost.files, cost.bytes, cost.shared, cost.reused),
            (14, 96 * MIB, 16 * MIB, 3)
        );
        rejected(x.clone(), Reason::TargetOpen);
        x.target.closed = true;
        x.target.engine = (5, 8);
        rejected(x, Reason::WrongVersion);
    }
    #[test]
    fn count_each_destination_once() {
        let i = inputs(&["b", "d"]);
        let plan = check(i.clone()).unwrap();
        assert_eq!(plan.bytes(), 96 * MIB);
        assert_eq!(plan.files(), 14);
        assert_eq!(plan.reused().len(), 3);
        assert_eq!(plan.traces[&key("T_Roof")].len(), 4);
        assert_eq!(plan.static_only(&i), Err(Error::Blocked));
        assert_eq!(check(inputs(&["b"])).unwrap().bytes(), 40 * MIB);
        assert_eq!(estimate(inputs(&["a", "d"])).status, "conflict");
        let mut changed = i.clone();
        changed.target.descriptor = [7; 32];
        assert_eq!(plan.compare(&changed), Err(Error::RevisionConflict));
        let mut changed = i.clone();
        entry(&mut changed).parts.remove("uexp");
        assert_eq!(plan.compare(&changed), Err(Error::RevisionConflict));
        let mut partial = i.clone();
        partial.target.existing.insert(
            key("SM_LampB"),
            BTreeMap::from([("uasset".into(), part(8, 3))]),
        );
        rejected(partial, Reason::Conflict);
        let mut different = i;
        different.sources[1]
            .packages
            .get_mut(&key("T_Shared"))
            .unwrap()
            .parts
            .get_mut("uasset")
            .unwrap()
            .digest = [98; 32];
        rejected(different, Reason::Conflict);
    }
    #[test]
    fn prospect_keeps_costs_and_dependencies_but_never_implies_module_verification() {
        use shijing_domain::transfer::proposal;
        let mut pending = inputs(&["b", "d"]);
        entry(&mut pending).modules.push("NavigationSystem".into());
        let cost = proposal(pending.clone()).unwrap();
        assert_eq!(
            (cost.bytes(), cost.files(), cost.reused().len()),
            (96 * MIB, 14, 3)
        );
        assert!(
            cost.validation()
                .iter()
                .any(|s| s.contains("NavigationSystem"))
        );
        assert_eq!(cost.static_only(&pending), Err(Error::Blocked));
        rejected(pending.clone(), Reason::UnknownModule);
        let mut swapped = pending.clone();
        swapped.sources.swap(0, 1);
        assert_eq!(cost.compare(&swapped), Err(Error::RevisionConflict));
        let mut absent = pending.clone();
        entry(&mut absent).parts.remove("uexp");
        assert_eq!(cost.compare(&absent), Err(Error::RevisionConflict));
        entry(&mut pending).modules.push("MyGame".into());
        assert_eq!(
            proposal(pending).err().unwrap().reason,
            Reason::UnknownModule
        );
    }
    #[test]
    fn references_and_evidence_fail_closed() {
        let base = inputs(&["b"]);
        let mut soft = base.clone();
        entry(&mut soft).edges.push((Edge::Soft, key("missing")));
        let plan = check(soft.clone()).unwrap();
        assert_eq!(plan.validation().len(), 1);
        assert_eq!(plan.static_only(&soft), Err(Error::Blocked));
        entry(&mut soft).edges.push((Edge::Hard, key("missing")));
        rejected(soft, Reason::MissingHard);
        let mut truncated = base.clone();
        entry(&mut truncated).complete = false;
        rejected(truncated, Reason::Truncated);
        let mut invalid = base.clone();
        entry(&mut invalid)
            .edges
            .push((Edge::Hard, "/Game/../X".into()));
        rejected(invalid, Reason::InvalidPath);
        let mut module = base.clone();
        entry(&mut module).modules.push("UserModule".into());
        rejected(module, Reason::UnknownModule);
        let mut missing = base.clone();
        entry(&mut missing).class = Class::Standalone { registered: false };
        rejected(missing, Reason::UnknownClass);
        let mut registered = base.clone();
        entry(&mut registered).class = Class::Standalone { registered: true };
        assert_eq!(check(registered).unwrap().validation().len(), 1);
        let mut incompatible = base.clone();
        entry(&mut incompatible).engine = (5, 10);
        rejected(incompatible, Reason::WrongVersion);
        let mut open = base.clone();
        open.target.closed = false;
        rejected(open, Reason::TargetOpen);
        let mut cycle = base;
        entry(&mut cycle).edges.push((Edge::Hard, key("SM_LampB")));
        assert!(check(cycle).is_ok());
        let mut parent = inputs(&["d"]);
        if let Class::Actor { parent: p, .. } = &mut entry(&mut parent).class {
            *p = Some(key("BP_Stop"));
        }
        entry(&mut parent).edges.push((Edge::Hard, key("BP_Stop")));
        rejected(parent, Reason::ParentCycle);
    }
}
