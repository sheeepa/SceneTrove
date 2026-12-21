//! A read-only project review never grants authority to launch, transfer, clean or undo.
use crate::{library::Link, packages::PackageStore, selection::Selection};
use shijing_domain::{
    AssetId, Error, Result, SourceId,
    catalog::Asset,
    inspection::{self, Descriptor},
    library::Relation,
    transfer::{self, Input, Package, Parts, Reason, SourceGraph, Target},
};
use std::{
    collections::{BTreeMap, HashMap, HashSet, VecDeque},
    sync::{Arc, Mutex},
};

pub trait Catalog: PackageStore {
    fn mount_root(&self, asset: &Asset) -> Result<Option<String>>;
    fn candidates(&self, source: &SourceId, physical: &str) -> Result<Vec<(String, AssetId)>>;
}
pub trait TargetReader: Send + Sync {
    fn open(&self, descriptor: &str) -> Result<Box<dyn TargetGuard>>;
}
pub trait TargetGuard {
    fn info(&self) -> &Descriptor;
    fn existing(&self, path: &str, remaining: &mut u64) -> Result<Parts>;
    fn unchanged(&self) -> Result<()>;
}
pub trait PackageReader: Send + Sync {
    fn parts(&self, link: &Link, asset: &Asset, remaining: &mut u64) -> Result<Parts>;
}
/// Stable presentation facts. Raw path segments are arguments, never message identifiers.
#[derive(Clone)]
pub struct Check {
    pub kind: &'static str,
    pub argument: String,
}
impl Check {
    fn new(kind: &'static str, argument: &str) -> Self {
        Self {
            kind,
            argument: argument.into(),
        }
    }
}
pub struct Evidence {
    pub version: crate::catalog::Version,
    pub links: Vec<Link>,
    pub approved: Vec<AssetId>,
    pub conversion: Vec<Asset>,
    pub info: Descriptor,
    pub input: Input,
    pub issues: Vec<String>,
    pub ambiguous: Vec<String>,
    pub ledger: Vec<Facts>,
}
pub struct Review {
    pub version: crate::catalog::Version,
    pub approved: Vec<AssetId>,
    pub conversion: Vec<Asset>,
    pub info: Descriptor,
    pub status: &'static str,
    pub message: String,
    pub notes: Vec<String>,
    pub ambiguous: Vec<String>,
    pub issue: Option<transfer::Issue>,
    pub estimate: Option<transfer::StaticCost>,
    pub ledger: Vec<Facts>,
}
#[derive(Clone)]
pub struct Facts {
    pub asset: Asset,
    pub metadata: shijing_domain::packages::Metadata,
    pub source: SourceId,
    pub key: String,
    pub package: String,
    pub class: String,
    pub engine: String,
    pub mount: String,
    pub comparison: &'static str,
    pub warnings: Vec<String>,
    pub checks: Vec<Check>,
    pub hard: Vec<String>,
    pub soft: Vec<String>,
    pub source_files: Parts,
    pub target_files: Parts,
}
pub struct ReadOnly {
    store: Arc<dyn Catalog>,
    reader: Arc<dyn PackageReader>,
    projects: Arc<dyn TargetReader>,
    slot: Mutex<()>,
}
type Paths = HashMap<String, Vec<AssetId>>;
struct Batch {
    sources: HashMap<(SourceId, Option<String>), Paths>,
    packages: HashMap<AssetId, Package>,
    existing: BTreeMap<String, Parts>,
    touched: HashSet<String>,
    ledger: Vec<Facts>,
    issues: Vec<String>,
    ambiguous: Vec<String>,
    left: u64,
    strings: usize,
    nodes: usize,
}
impl Batch {
    fn new() -> Self {
        Self {
            sources: HashMap::new(),
            packages: HashMap::new(),
            existing: BTreeMap::new(),
            touched: HashSet::new(),
            ledger: vec![],
            issues: vec![],
            ambiguous: vec![],
            left: 2 * 1024 * 1024 * 1024,
            strings: 2 * 1024 * 1024,
            nodes: 4096,
        }
    }
    fn charge(&mut self, n: usize) -> Result<()> {
        self.strings = self.strings.checked_sub(n).ok_or(Error::Blocked)?;
        Ok(())
    }
    fn stop(&mut self, reason: String) -> Result<()> {
        self.charge(reason.len())?;
        self.issues.push(reason);
        Ok(())
    }
}
impl ReadOnly {
    pub fn new(
        store: Arc<dyn Catalog>,
        reader: Arc<dyn PackageReader>,
        projects: Arc<dyn TargetReader>,
    ) -> Self {
        Self {
            store,
            reader,
            projects,
            slot: Mutex::new(()),
        }
    }
    pub fn gather(
        &self,
        select: &Selection,
        scene: &str,
        revision: u64,
        descriptor: &str,
    ) -> Result<Evidence> {
        let _guard = self.slot.try_lock().map_err(|_| Error::Busy)?;
        let version = self.store.current_version()?;
        let approved = select.approved(scene, revision)?;
        let project = self.projects.open(descriptor)?;
        let info = project.info().clone();
        let links = self.store.list()?.1;
        for link in &links {
            if matches!(
                link.origin.relation(&info.origin)?,
                Relation::Duplicate | Relation::Nested
            ) {
                return Err(Error::Blocked);
            }
        }
        let mut batch = Batch::new();
        let mut graphs = Vec::new();
        let mut conversion = vec![];
        for id in &approved {
            let asset = self.store.detail(id)?;
            if shijing_domain::representation::Format::candidate(&asset.key)
                .is_some_and(|f| f != shijing_domain::representation::Format::Unreal)
            {
                batch.stop("所选文件需先转换为 UE 资产。".into())?;
                conversion.push(asset);
                continue;
            }
            let link = links
                .iter()
                .find(|s| s.id == asset.source && s.state == "active")
                .ok_or(Error::NotVisible)?;
            graphs.push(self.graph(&mut batch, project.as_ref(), link, asset)?);
        }
        project.unchanged()?;
        let after = self.store.current_version()?;
        if after.scope != version.scope
            || after.catalog != version.catalog
            || select.approved(scene, revision)? != approved
        {
            return Err(Error::RevisionConflict);
        }
        let input = Input {
            scene: scene.to_owned(),
            revision,
            sources: graphs,
            target: Target {
                identity: info.name.clone(),
                descriptor: info.digest,
                content_id: info.content.clone(),
                engine: info.engine,
                existing: batch.existing,
                closed: false,
            },
        };
        Ok(Evidence {
            version,
            links,
            approved,
            conversion,
            info,
            input,
            issues: batch.issues,
            ambiguous: batch.ambiguous,
            ledger: batch.ledger,
        })
    }
    pub fn inspect(
        &self,
        select: &Selection,
        scene: &str,
        revision: u64,
        descriptor: &str,
    ) -> Result<Review> {
        let Evidence {
            version,
            approved,
            conversion,
            info,
            input,
            issues: mut notes,
            ambiguous,
            ledger,
            ..
        } = self.gather(select, scene, revision, descriptor)?;
        if !info.modules.is_empty() {
            notes.push("目标声明了代码模块，需核对构建环境，未运行项目代码。".into())
        }
        let collisions = ledger
            .iter()
            .filter(|f| !f.target_files.is_empty() && f.source_files != f.target_files)
            .map(|f| f.package.as_str())
            .collect::<Vec<_>>();
        let mut issue_detail = None;
        let mut estimate = None;
        let (status, message) = if !collisions.is_empty() {
            notes.push(format!(
                "目标中有 {} 个同名包的主文件或附属文件不同。未替换任何文件。",
                collisions.len()
            ));
            ("conflict", "发现目标内容冲突".to_owned())
        } else if !conversion.is_empty() {
            ("blocked", "部分确定项需先转换为 UE 资产".into())
        } else {
            match transfer::inspect(input) {
                Ok(cost) if notes.is_empty() => {
                    notes.push(format!(
                    "预计新增 {} 个文件，共 {} 字节。共享内容 {} 字节。目标字节相同的包 {} 个。",
                    cost.files, cost.bytes, cost.shared, cost.reused
                ));
                    notes.extend(cost.validation.iter().cloned());
                    estimate = Some(cost);
                    ("needsValidation", "静态检查完成，仍需引擎验证".into())
                }
                Ok(_) => ("blocked", "证据仍有缺口，未估算总量".into()),
                Err(issue) => {
                    let conflict = issue.reason == Reason::Conflict;
                    if !issue.chain.is_empty() {
                        notes.push(issue.chain.join(" → "))
                    }
                    notes.push(why(issue.reason.clone()).to_owned());
                    issue_detail = Some(issue);
                    (
                        if conflict { "conflict" } else { "blocked" },
                        if conflict {
                            "发现路径或内容冲突"
                        } else {
                            "静态预查未通过"
                        }
                        .into(),
                    )
                }
            }
        };
        notes.push(
            "未启动引擎。引擎内容、启用插件、已加载和未保存的包、定位与撤回均未验证。工程零写入。"
                .into(),
        );
        Ok(Review {
            version,
            approved,
            conversion,
            info,
            status,
            message,
            notes,
            ambiguous,
            issue: issue_detail,
            estimate,
            ledger,
        })
    }
    fn graph(
        &self,
        batch: &mut Batch,
        target: &dyn TargetGuard,
        link: &Link,
        asset: Asset,
    ) -> Result<SourceGraph> {
        let root = (link.id.clone(), self.store.mount_root(&asset)?);
        if !batch.sources.contains_key(&root) {
            let mut map = Paths::new();
            if let Some(physical) = &root.1 {
                for (name, id) in self.store.candidates(&link.id, physical)? {
                    map.entry(name.to_lowercase()).or_default().push(id);
                }
            }
            batch.sources.insert(root.clone(), map);
        }
        let mut graph = SourceGraph {
            asset: asset.id.clone(),
            identity: link.id.0.clone(),
            revision: link.revision,
            entry: String::new(),
            packages: BTreeMap::new(),
        };
        let mut pending = VecDeque::from([asset.id.clone()]);
        let mut visited = HashSet::new();
        while let Some(id) = pending.pop_front() {
            if !visited.insert(id.clone()) {
                continue;
            }
            batch.nodes = batch.nodes.checked_sub(1).ok_or(Error::Blocked)?;
            let package = if let Some(known) = batch.packages.get(&id) {
                known.clone()
            } else {
                let current = self.store.detail(&id)?;
                if current.source != link.id {
                    return Err(Error::NotVisible);
                }
                let p = self.describe(batch, target, link, &current, &root)?;
                batch.packages.insert(id.clone(), p.clone());
                p
            };
            let name = package.tag.clone();
            if graph.asset == id {
                graph.entry = name.clone()
            }
            for (_, to) in &package.edges {
                if !inspection::game_path(to) {
                    continue;
                }
                if let Some(found) = batch.sources[&root].get(&to.to_lowercase()) {
                    if let [next] = found.as_slice() {
                        if !visited.contains(next) {
                            pending.push_back(next.clone());
                        }
                    } else {
                        batch.stop(format!("同一来源存在多份候选  {to}"))?;
                        batch.ambiguous.push(to.clone());
                    }
                }
            }
            if pending.len() > 16384 || graph.packages.insert(name, package).is_some() {
                return Err(Error::Blocked);
            }
        }
        Ok(graph)
    }
    fn describe(
        &self,
        batch: &mut Batch,
        project: &dyn TargetGuard,
        link: &Link,
        asset: &Asset,
        root: &(SourceId, Option<String>),
    ) -> Result<Package> {
        let meta = self.store.metadata(asset)?.ok_or(Error::Blocked)?;
        let name = &meta.candidate;
        let issue_start = batch.issues.len();
        let mut checks = Vec::new();
        let safe = root.1.is_some()
            && inspection::game_path(name)
            && matches!(meta.mount.as_str(), "relative" | "matched");
        if !safe {
            batch.stop(format!("内容挂载未核实  {}", asset.key))?;
            checks.push(Check::new("unverifiedMount", &asset.key));
        } else if batch.sources[root]
            .get(&name.to_lowercase())
            .is_none_or(|a| a.as_slice() != std::slice::from_ref(&asset.id))
        {
            batch.stop(format!("包路径不唯一  {name}"))?;
            checks.push(Check::new("ambiguousPackage", name));
        }
        if batch.ledger.len() >= 1024 {
            return Err(Error::Blocked);
        }
        batch.charge(
            asset.key.len()
                + name.len()
                + meta.engine.len()
                + meta.exported.len()
                + meta
                    .hard
                    .iter()
                    .chain(&meta.soft)
                    .map(|n| n.len() + 4)
                    .sum::<usize>(),
        )?;
        let parts = self.reader.parts(link, asset, &mut batch.left)?;
        if safe && batch.touched.insert(name.clone()) {
            let files = project.existing(name, &mut batch.left)?;
            if !files.is_empty() {
                batch.existing.insert(name.clone(), files);
            }
        }
        let package = inspection::describe(&meta, parts);
        for (kind, to) in &package.edges {
            if *kind == transfer::Edge::Hard
                && inspection::game_path(to)
                && !batch.sources[root].contains_key(&to.to_lowercase())
            {
                batch.stop(format!("缺失硬引用  {name} → {to}"))?;
                checks.push(Check::new("missingHard", to));
            }
            if !inspection::game_path(to) {
                let mount = to.split('/').nth(1).unwrap_or_default();
                let (kind, why) = match project.info().plugins.get(mount) {
                    Some(true) => ("pluginUnverified", "插件已声明启用，尚未验证挂载"),
                    Some(false) => ("pluginDisabled", "目标已禁用该插件"),
                    None => ("otherMount", "目标挂载未知"),
                };
                checks.push(Check::new(kind, to));
                batch.stop(format!("{why}  {to}"))?;
            }
        }
        let mut warnings = batch.issues[issue_start..].to_vec();
        if package.engine.0 != 5 || package.engine > project.info().engine {
            checks.push(Check::new("version", &meta.engine));
            warnings.push(format!(
                "需核对源 UE {} 到目标 {}.{} 的版本转换。",
                meta.engine,
                project.info().engine.0,
                project.info().engine.1
            ));
        }
        let modules = package
            .modules
            .iter()
            .filter(|m| !transfer::known_module(m))
            .cloned()
            .collect::<Vec<_>>();
        if !modules.is_empty() {
            checks.push(Check::new("modules", &modules.join(", ")));
            warnings.push(format!("模块待核实  {}", modules.join("、")))
        }
        if matches!(package.class, transfer::Class::Unknown) {
            checks.push(Check::new("unsupportedType", ""));
            warnings.push("类型无法用于静态传递".into())
        }
        let comparison = if !safe {
            "unknown"
        } else if let Some(files) = batch.existing.get(name) {
            if *files == package.parts {
                "same"
            } else {
                "different"
            }
        } else {
            "absent"
        };
        if comparison == "different" {
            checks.push(Check::new("different", ""));
            warnings.push("目标同名文件的内容或组成不同".into())
        }
        batch.charge(warnings.iter().map(|s| s.len()).sum())?;
        batch.ledger.push(Facts {
            asset: asset.clone(),
            metadata: meta.clone(),
            comparison,
            warnings,
            checks,
            source: link.id.clone(),
            key: asset.key.clone(),
            class: meta.exported,
            engine: meta.engine,
            mount: meta.mount,
            package: name.clone(),
            source_files: package.parts.clone(),
            target_files: batch.existing.get(name).cloned().unwrap_or_default(),
            hard: meta.hard.into_iter().collect(),
            soft: meta.soft.into_iter().collect(),
        });
        Ok(package)
    }
}
pub(crate) fn why(r: Reason) -> &'static str {
    match r {
        Reason::Conflict => "存在同路径不同内容、大小写冲突或同批包冲突。未覆盖目标。",
        Reason::Identity => "包或目标身份不足。",
        Reason::InvalidPath => "仅可检查已核实的 /Game 挂载。",
        Reason::UnknownClass => "类型证据不足，地图、重定向器等不能当作静态模型。",
        Reason::UnknownModule => "缺少模块证明，或引用了未受支持的代码模块。",
        Reason::WrongVersion => "保存版本未知、涉及跨代转换、目标版本不支持或低于源版本。",
        Reason::MissingSoft => "本次隔离导入需要核对软引用末端，当前来源缺少对应包。",
        Reason::MissingHard => "在当前来源找不到唯一的硬引用目标。",
        Reason::Parent | Reason::ParentCycle => "蓝图继承关系未核实或存在循环。",
        Reason::Truncated => "包内证据不全或依赖图超过安全上限。",
        Reason::Part => "主文件或附属文件未能核实。",
        Reason::Overflow => "容量超出计量范围。",
        Reason::TargetOpen => "目标仍处于打开状态。",
    }
}
