use std::collections::BTreeMap;

#[derive(Debug, PartialEq, Eq, PartialOrd, Ord, Clone, Copy)]
pub enum Origin {
    Pinned,
    Showcase,
    Original,
    Stage,
    Montage,
}
impl Origin {
    pub const AUTOMATIC: [Self; 3] = [Self::Showcase, Self::Original, Self::Stage];
}
pub fn pack_art(key: &str) -> bool {
    !key.contains('/') || explicit_art(key)
}
pub fn explicit_art(key: &str) -> bool {
    key.split('/').any(|part| {
        let part = part.to_lowercase();
        [
            "showcase",
            "preview",
            "cover",
            "poster",
            "banner",
            "screenshots",
            "封面",
            "预览",
        ]
        .iter()
        .any(|label| part.split(['.', ' ', '-', '_']).any(|s| s == *label))
    })
}
pub fn showcase(name: &str) -> bool {
    name.to_ascii_lowercase().contains("showcase")
}
pub fn cover(candidates: &[(Origin, Option<Vec<u8>>)]) -> Option<(Origin, &[u8])> {
    candidates
        .iter()
        .filter_map(|(o, png)| png.as_deref().map(|p| (*o, p)))
        .min_by_key(|(o, _)| *o)
}
#[derive(Default)]
pub struct Folder {
    pub count: usize,
    pub children: BTreeMap<String, Folder>,
}
impl Folder {
    pub fn insert(&mut self, key: &str) {
        self.count += 1;
        if let Some((dir, next)) = key.split_once('/') {
            self.children
                .entry(dir.to_owned())
                .or_default()
                .insert(next);
        }
    }
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn explicit_wins_and_missing_is_not_a_cover() {
        let inputs = [
            (Origin::Original, Some(vec![1])),
            (Origin::Showcase, Some(vec![2])),
            (Origin::Pinned, Some(vec![3])),
        ];
        assert_eq!(cover(&inputs).unwrap().0, Origin::Pinned);
        assert_eq!(cover(&inputs[..2]).unwrap().0, Origin::Showcase);
        assert!(cover(&[(Origin::Stage, None)]).is_none());
        let mut root = Folder::default();
        root.insert("Content/City/Light/A.uasset");
        assert_eq!(
            root.children["Content"].children["City"].children["Light"].count,
            1
        );
    }
}
