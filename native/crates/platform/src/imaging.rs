//! In-memory WIC decoding restricted to the built-in PNG and JPEG decoders.
use shijing_application::media::{ImageDecoder, Pixels};
use windows::Win32::{Graphics::Imaging::*, System::Com::*};
pub struct Imaging;
struct Apartment;
impl Drop for Apartment {
    fn drop(&mut self) {
        // Only constructed after CoInitializeEx succeeds on this thread.
        unsafe { CoUninitialize() }
    }
}
impl ImageDecoder for Imaging {
    fn pixels(&self, bytes: &[u8], embedded: bool) -> Option<Pixels> {
        self.decode(bytes, embedded, 2048, 8 * 1024 * 1024)
    }
    fn picture(&self, bytes: &[u8]) -> Option<Pixels> {
        self.decode(bytes, false, 16384, shijing_application::formats::MAX_FILE)
    }
}
impl Imaging {
    fn decode(&self, bytes: &[u8], embedded: bool, limit: u32, cap: usize) -> Option<Pixels> {
        if bytes.len() > cap {
            return None;
        }
        let class = if bytes.starts_with(b"\x89PNG\r\n\x1a\n") {
            CLSID_WICPngDecoder
        } else if bytes.starts_with(&[0xff, 0xd8, 0xff]) {
            CLSID_WICJpegDecoder
        } else {
            return None;
        };
        // Synchronous frame conversion. The input slice outlives the stream and all COM objects.
        // Pixel count and stride are bounded before copying into an exact-size destination.
        unsafe {
            CoInitializeEx(None, COINIT_MULTITHREADED).ok().ok()?;
            let _apt = Apartment;
            let factory: IWICImagingFactory =
                CoCreateInstance(&CLSID_WICImagingFactory, None, CLSCTX_INPROC_SERVER).ok()?;
            let stream = factory.CreateStream().ok()?;
            stream.InitializeFromMemory(bytes).ok()?;
            let decoder: IWICBitmapDecoder =
                CoCreateInstance(&class, None, CLSCTX_INPROC_SERVER).ok()?;
            decoder
                .Initialize(&stream, WICDecodeMetadataCacheOnDemand)
                .ok()?;
            if decoder.GetFrameCount().ok()? != 1 {
                return None;
            }
            let frame = decoder.GetFrame(0).ok()?;
            let (mut width, mut height) = (0, 0);
            frame.GetSize(&mut width, &mut height).ok()?;
            if !(1..=limit).contains(&width)
                || !(1..=limit).contains(&height)
                || width as usize * height as usize > shijing_application::formats::MAX_PIXELS
            {
                return None;
            }
            let converter = factory.CreateFormatConverter().ok()?;
            let format = if embedded {
                GUID_WICPixelFormat24bppBGR
            } else {
                GUID_WICPixelFormat24bppRGB
            };
            converter
                .Initialize(
                    &frame,
                    &format,
                    WICBitmapDitherTypeNone,
                    None,
                    0.,
                    WICBitmapPaletteTypeCustom,
                )
                .ok()?;
            let mut rgb = vec![[0u8; 3]; (width * height) as usize];
            converter
                .CopyPixels(std::ptr::null(), 3 * width, rgb.as_flattened_mut())
                .ok()?;
            Some(Pixels { width, height, rgb })
        }
    }
}
