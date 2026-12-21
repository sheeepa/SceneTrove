use crate::selection::Selection;
use shijing_domain::{
    AssetId, Error, Result,
    bridge::{Context, Pairing},
};

/// Only an editor adapter can supply observed process and memory state.
pub trait EditorPort {
    fn observed(&self) -> Result<Context>;
}
pub struct Bridge<'a> {
    pub pairing: &'a Pairing,
    pub editor: &'a dyn EditorPort,
    pub selection: &'a Selection,
}
impl Bridge<'_> {
    pub fn preview(
        &self,
        scene: &str,
        revision: u64,
        now: u64,
        add: &[String],
        reuse: &[String],
    ) -> Result<Vec<AssetId>> {
        self.pairing
            .review(&self.editor.observed()?, now, add, reuse)?;
        let approved = self.selection.approved(scene, revision)?;
        self.pairing
            .review(&self.editor.observed()?, now, add, reuse)?;
        if approved.is_empty() {
            return Err(Error::Blocked);
        }
        Ok(approved)
    }
}
