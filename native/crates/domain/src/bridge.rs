use crate::{Error, Result};
use std::collections::BTreeSet;

#[derive(Clone, PartialEq, Eq)]
pub struct Editor {
    pub pid: u32,
    pub started: u64,
    pub descriptor: String,
    pub project_identity: String,
    pub session: String,
    pub instance: String,
    pub major: u16,
}
pub struct Pairing {
    pub editor: Editor,
    pub expires: u64,
    pub trial: bool,
}
pub struct Context {
    pub editor: Editor,
    pub connected: bool,
    pub loaded: BTreeSet<String>,
    pub dirty: BTreeSet<String>,
}
impl Pairing {
    pub fn verify(&self, ctx: &Context, now: u64) -> Result<()> {
        let editor = &self.editor;
        let bytes = editor.descriptor.as_bytes();
        if !ctx.connected
            || self.trial
            || now >= self.expires
            || editor.major != 1
            || editor != &ctx.editor
            || editor.session.is_empty()
            || editor.project_identity.is_empty()
            || editor.started == 0
            || editor.pid == 0
            || !matches!(bytes, [b'A'..=b'Z' | b'a'..=b'z', b':', b'/' | b'\\', ..])
            || !editor.descriptor.ends_with(".uproject")
            || editor.descriptor.contains("..")
        {
            return Err(Error::CapabilityDenied);
        }
        Ok(())
    }
    pub fn review(&self, ctx: &Context, now: u64, add: &[String], reuse: &[String]) -> Result<()> {
        self.verify(ctx, now)?;
        let has =
            |group: &BTreeSet<String>, k: &str| group.iter().any(|x| x.eq_ignore_ascii_case(k));
        if add
            .iter()
            .any(|k| has(&ctx.loaded, k) || has(&ctx.dirty, k))
            || reuse.iter().any(|k| has(&ctx.dirty, k))
        {
            return Err(Error::Blocked);
        }
        Ok(())
    }
}
#[derive(Debug, PartialEq, Eq)]
pub enum Next {
    Reconcile,
    AwaitReceipt,
    LocateOnly,
    Located,
    Review,
}
pub fn after_submission(receipt: Option<bool>, located: bool, online: bool) -> Next {
    match (online, receipt, located) {
        (false, _, _) => Next::Reconcile,
        (_, None, _) => Next::AwaitReceipt,
        (_, Some(false), _) => Next::Review,
        (_, Some(true), false) => Next::LocateOnly,
        (_, Some(true), true) => Next::Located,
    }
}
