use shijing_application::{
    formats::{Inputs, Inspect, Reader, Report},
    media::ImageDecoder,
};
use shijing_domain::representation::{Contract, Format};
pub struct Local;
impl Reader for Local {
    fn contract(&self, f: Format) -> Option<Contract> {
        (f.enabled() && f != Format::Unreal).then_some(Contract::BUILTIN)
    }
    fn inspect(
        &self,
        format: Format,
        data: &[u8],
        access: &mut dyn Inputs,
        decoder: &dyn ImageDecoder,
    ) -> Inspect<Report> {
        match format {
            Format::Gltf | Format::Glb => {
                crate::gltf::inspect(data, format == Format::Glb, access, decoder)
            }
            Format::Obj => crate::obj::inspect(data, access, decoder),
            Format::Fbx => crate::fbx::inspect(data, access, decoder),
            f if f.picture() => crate::surface::inspect(format, data, decoder),
            _ => Err("unsupportedFormat"),
        }
    }
    fn valid(&self, png: &[u8]) -> bool {
        crate::png::verified(png).is_some_and(|p| p.len() == png.len())
    }
}
