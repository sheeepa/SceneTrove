//! Short-lived, nonce-bound messages in a single registered scratch project.
//! An observation never grants write access, even if all process checks succeed.
use crate::{
    open, pin,
    targets::{Registry, read_one, write_new},
    win, win_process, win_receipt,
};
use serde::Deserialize;
use shijing_application::{
    observer::{Object, Observation, Port, Verb},
    targets::{Project, ProjectStore},
};
use shijing_domain::{
    Error, Result,
    bridge::{Context, Editor},
    inspection::game_path,
};
use std::{
    collections::BTreeSet,
    fs,
    path::{Path, PathBuf},
    time::{Duration, Instant, SystemTime, UNIX_EPOCH},
};
pub fn now() -> u64 {
    SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .map_or(u64::MAX, |v| v.as_secs())
}
fn hex(data: &[u8]) -> String {
    use std::fmt::Write;
    let mut text = String::new();
    for n in data {
        let _ = write!(&mut text, "{n:02x}");
    }
    text
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Hello {
    major: u16,
    pid: u32,
    session: String,
    descriptor: String,
}
#[derive(Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
struct Row {
    name: String,
    loaded: bool,
    dirty: bool,
    object: Option<String>,
    class_name: Option<String>,
    slots: Option<usize>,
    skeleton: Option<String>,
    generated: Option<String>,
    parent: Option<String>,
    default_object: Option<bool>,
    native_parent: Option<String>,
    compile_warning: Option<bool>,
    components: Option<usize>,
    mesh_components: Option<usize>,
    bound_meshes: Option<usize>,
    graph_templates: Option<usize>,
    script_functions: Option<usize>,
}
#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Response {
    major: u16,
    pid: u32,
    session: String,
    descriptor: String,
    nonce: String,
    instance: String,
    identity: String,
    verb: String,
    ok: bool,
    rows: Vec<Row>,
    #[serde(default)]
    selected: Vec<String>,
}
fn same(descriptor: &str, target: &Project) -> bool {
    descriptor
        .replace('/', "\\")
        .eq_ignore_ascii_case(&target.descriptor)
}
fn live(inbox: &Path, expected: &Path, p: &Project) -> Result<(Hello, u64)> {
    let mut found = None;
    for (i, e) in fs::read_dir(inbox).map_err(|_| Error::Blocked)?.enumerate() {
        if i >= 6200 {
            return Err(Error::Blocked);
        }
        let e = e.map_err(|_| Error::Blocked)?;
        let name = e.file_name().into_string().map_err(|_| Error::Blocked)?;
        if !name.starts_with("hello-") || !name.ends_with(".json") {
            continue;
        }
        let hello: Hello =
            serde_json::from_slice(&read_one(&e.path(), 4096)?).map_err(|_| Error::Blocked)?;
        if hello.major != 1
            || hello.session.len() != 32
            || !hello.session.bytes().all(|b| b.is_ascii_hexdigit())
            || name != format!("hello-{}.json", hello.session)
            || !same(&hello.descriptor, p)
        {
            return Err(Error::CapabilityDenied);
        }
        if let Ok(birth) = win_process::editor_started(hello.pid, expected) {
            if found.is_some() {
                return Err(Error::Busy);
            }
            found = Some((hello, birth));
        }
    }
    found.ok_or(Error::ProviderUnavailable)
}

pub(crate) fn image(root: &Path) -> Result<PathBuf> {
    let expected = root.join("Probe/UE/Engine/Binaries/Win64/UnrealEditor-Cmd.exe");
    let _pin = pin(expected.parent().ok_or(Error::Blocked)?)?;
    let mut file = open(&expected, false)?;
    let size = file.metadata().map_err(|_| Error::Blocked)?.len();
    if size != 546232
        || hex(&win::hash_file(&mut file, size)?)
            != "54813a1029d6cf72e4dbb5306511001a095297ad9ba9ed5a088969ec0320cd60"
    {
        return Err(Error::Blocked);
    }
    Ok(expected)
}

impl Port for Registry {
    fn observe(
        &self,
        target: &Project,
        instance: &str,
        verb: Verb,
        packages: &[String],
    ) -> Result<Observation> {
        let host = self.project_root(&target.id)?;
        let inbox = host.join("BridgeInbox");
        let base = host.ancestors().nth(3).ok_or(Error::Blocked)?;
        let _pin = pin(&inbox)?;
        let expected = image(base)?;
        if self.inspect(&target.id)?.identity != target.identity
            || packages.len() > 1024
            || !packages.iter().all(|s| game_path(s))
        {
            return Err(Error::Blocked);
        }
        let (hello, started) = live(&inbox, &expected, target)?;
        let nonce = hex(&win_receipt::random()?[..18]);
        let action = match verb {
            Verb::Pair => "pair",
            Verb::Status => "status",
            Verb::Verify => "verify",
            Verb::Locate => "locate",
        };
        let frame=serde_json::to_vec(&serde_json::json!({"nonce":nonce,"major":1,"instance":instance,"session":hello.session,
            "issued":now(),"descriptor":target.descriptor,"identity":target.identity,"verb":action,"packages":packages})).map_err(|_|Error::Blocked)?;
        let path = inbox.join(format!("answer-{nonce}.json"));
        if frame.len() > 524288 || path.try_exists().map_err(|_| Error::Blocked)? {
            return Err(Error::Blocked);
        }
        write_new(&inbox.join(format!("ask-{nonce}.json")), &frame)?;
        let tick = Instant::now();
        let limit = if matches!(verb, Verb::Pair | Verb::Status) {
            5
        } else {
            90
        };
        let reply: Response = loop {
            if tick.elapsed() > Duration::from_secs(limit) {
                return Err(Error::ProviderUnavailable);
            }
            if path.try_exists().map_err(|_| Error::Blocked)?
                && let Ok(data) = read_one(&path, 2 * 1024 * 1024)
            {
                break serde_json::from_slice(&data).map_err(|_| Error::Blocked)?;
            }
            std::thread::sleep(Duration::from_millis(40));
        };
        if !reply.ok
            || reply.nonce != nonce
            || reply.major != 1
            || reply.pid != hello.pid
            || reply.session != hello.session
            || reply.instance != instance
            || reply.identity != target.identity
            || !same(&reply.descriptor, target)
            || reply.verb != action
            || reply.rows.len() != packages.len()
            || win_process::editor_started(reply.pid, &expected)? != started
        {
            return Err(Error::CapabilityDenied);
        }
        let mut loaded = BTreeSet::new();
        let mut dirty = BTreeSet::new();
        let mut rows = Vec::new();
        for row in reply.rows {
            if row.loaded {
                loaded.insert(row.name.clone());
            }
            if row.dirty {
                dirty.insert(row.name.clone());
            }
            let actor = match (
                row.native_parent,
                row.compile_warning,
                row.components,
                row.mesh_components,
                row.bound_meshes,
                row.graph_templates,
                row.script_functions,
            ) {
                (None, None, None, None, None, None, None) => None,
                (
                    Some(native_parent),
                    Some(compile_warning),
                    Some(components),
                    Some(mesh_components),
                    Some(bound_meshes),
                    Some(graph_templates),
                    Some(script_functions),
                ) => Some(shijing_application::observer::ActorFacts {
                    native_parent,
                    compile_warning,
                    components,
                    mesh_components,
                    bound_meshes,
                    graph_templates,
                    script_functions,
                }),
                _ => return Err(Error::Blocked),
            };
            rows.push(Object {
                actor,
                package: row.name,
                name: row.object,
                class: row.class_name,
                slots: row.slots,
                skeleton: row.skeleton,
                generated: row.generated,
                parent: row.parent,
                default_object: row.default_object.unwrap_or(false),
            });
        }
        let editor = Editor {
            pid: hello.pid,
            started,
            descriptor: target.descriptor.clone(),
            project_identity: target.identity.clone(),
            session: hello.session,
            instance: instance.into(),
            major: 1,
        };
        Ok(Observation {
            context: Context {
                editor,
                connected: true,
                loaded,
                dirty,
            },
            nonce,
            rows,
            selected: reply.selected,
        })
    }
}
