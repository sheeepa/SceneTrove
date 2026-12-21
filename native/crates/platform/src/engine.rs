//! Read-only installation evidence. No UE launch, SDK discovery or user project loading.
use crate::{digest, open, pin, win, win_engine};
use shijing_application::qualification::Installation;
use shijing_domain::{Error, Result, binding::Digest, inspection::safe_component};
use std::{collections::BTreeSet, path::Path};

const DLL: &[(&str, &str)] = &[
    (
        "CoreUObject",
        "BE1AB3A829D8D9E9C8DCF46DA6A8AA375D8230BFC5FFAA0469D4741C22807999",
    ),
    (
        "Engine",
        "5AC37F5C0205EEE1B3A5A9B7F25EDB82D08795F14BEF282646E6073B66A23769",
    ),
    (
        "UnrealEd",
        "2E045B99B7D20DA65F7A3A94759452985287F56332326CE515078F936904B56B",
    ),
    (
        "NavigationSystem",
        "7C2BBBAC62CB1F4E5F384C9FF04B832EE236B8E315803465B835C900CB5C1D8F",
    ),
    (
        "Landscape",
        "2E01ADFCCAB9D61780BAABD4F702FA3BE5B77FE99D89EEB275FD3EF406FD1369",
    ),
    (
        "BlueprintGraph",
        "08118CAD395715A8E59CBDE536BB12FBB32F3A4CFB0DFA8B3DD4FA6DF92CF3E0",
    ),
    (
        "ClothingSystemRuntimeNv",
        "B036A1987C04421B225870C0B8802173CB5AF07323C9CE45BBFAEC5FF81C988C",
    ),
    (
        "ClothingSystemRuntimeCommon",
        "8EF807AA899E1BBE3F1D1CF4908E1C142BD22F5C7412683F4515292ACE289203",
    ),
];
fn file(root: &Path, key: &str, expected: Option<&str>, data: &mut Vec<u8>) -> Result<()> {
    let path = root.join(key);
    let _chain = pin(path.parent().ok_or(Error::Blocked)?)?;
    let mut input = open(&path, false)?;
    win::plain_stream(&input, false)?;
    let n = input.metadata().map_err(|_| Error::Blocked)?.len();
    if n == 0 || n > 256 << 20 {
        return Err(Error::Blocked);
    }
    let hash = win::hash_file(&mut input, n)?;
    if let Some(pin) = expected {
        let value: String = hash.iter().map(|x| format!("{x:02X}")).collect();
        if value != pin {
            return Err(Error::Blocked);
        }
    }
    data.extend(digest(key.as_bytes())?);
    data.extend(win::identity(&input)?);
    data.extend(hash);
    Ok(())
}
pub struct Installed;
impl Installation for Installed {
    fn measure(&self, modules: &BTreeSet<String>, assets: &BTreeSet<String>) -> Result<Digest> {
        let root = win_engine::installation()?;
        crate::check_path(&root)?;
        win::local_volume(&root)?;
        let _root = pin(&root)?;
        let mut proof = Vec::new();
        // Pinned module manifest maps DLL names below to BuildId 61469031.
        for (key, hash) in [
            (
                "Build/Build.version",
                "1965DACF6D9F44B2D72E594DB5DBC3441625F7A8A0EC996FFCA9CA4E90BAE624",
            ),
            (
                "Binaries/Win64/UnrealEditor.modules",
                "78E2F2DE667138F811F5568BA7935F365381AA679D4001F60981BF37A95EBB3A",
            ),
            (
                "Binaries/Win64/UnrealEditor-Cmd.exe",
                "54813A1029D6CF72E4DBB5306511001A095297AD9BA9ED5A088969EC0320CD60",
            ),
            (
                "Config/BaseEngine.ini",
                "6D72FBBE6B677C5A2B4DA7CE8253E46EDDA246F41ABB8B95B9265B170EB1B67A",
            ),
        ] {
            file(&root, key, Some(hash), &mut proof)?
        }
        for name in modules {
            let m = if name == "ClothingSystemRuntime" {
                "ClothingSystemRuntimeNv"
            } else {
                name
            };
            let (_, hash) = DLL.iter().find(|(s, _)| *s == m).ok_or(Error::Blocked)?;
            file(
                &root,
                &format!("Binaries/Win64/UnrealEditor-{m}.dll"),
                Some(hash),
                &mut proof,
            )?;
        }
        if assets.len() > 512 {
            return Err(Error::Blocked);
        }
        for name in assets {
            let path = name.strip_prefix("/Engine/").ok_or(Error::Blocked)?;
            if !path
                .split('/')
                .all(|s| safe_component(&s.replace('-', "_")))
            {
                return Err(Error::Blocked);
            }
            file(&root, &format!("Content/{path}.uasset"), None, &mut proof)?;
        }
        digest(&proof)
    }
}
