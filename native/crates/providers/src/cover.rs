use super::png;
use shijing_application::{media::Pixels, packs::Composer};
pub struct Panels;
const WIDTH: usize = 576;
const HEIGHT: usize = 384;

impl Composer for Panels {
    fn input(&self, data: &[u8]) -> Option<Vec<u8>> {
        if data.starts_with(&[0xff, 0xd8, 0xff]) && data.ends_with(&[0xff, 0xd9]) {
            Some(data.to_vec())
        } else {
            png::decoder_input(data)
        }
    }
    fn compose(&self, pictures: &[Pixels]) -> Option<Vec<u8>> {
        // The first, already-authorized preview keeps the largest slot. Single
        // artwork and mixed portrait/landscape previews always fit in full.
        let frames: &[(usize, usize, usize, usize)] = match pictures.len() {
            1 => &[(0, 0, WIDTH, HEIGHT)],
            2 => &[(0, 0, 286, HEIGHT), (290, 0, 286, HEIGHT)],
            3 => &[
                (0, 0, 382, HEIGHT),
                (386, 0, 190, 190),
                (386, 194, 190, 190),
            ],
            4 => &[
                (0, 0, 286, 190),
                (290, 0, 286, 190),
                (0, 194, 286, 190),
                (290, 194, 286, 190),
            ],
            _ => return None,
        };
        let mut result = vec![[19, 19, 21]; WIDTH * HEIGHT];
        for (p, &(x0, y0, cw, ch)) in pictures.iter().zip(frames) {
            let (w, h) = (p.width as usize, p.height as usize);
            if w == 0 || h == 0 || w > 2048 || h > 2048 || p.rgb.len() != w * h {
                return None;
            }
            let (dw, dh) = if w * ch > h * cw {
                (cw, (h * cw / w).max(1))
            } else {
                ((w * ch / h).max(1), ch)
            };
            for y in 0..dh {
                let dest = (y0 + (ch - dh) / 2 + y) * WIDTH + x0 + (cw - dw) / 2;
                for x in 0..dw {
                    result[dest + x] =
                        p.rgb[(2 * y + 1) * h / (2 * dh) * w + (2 * x + 1) * w / (2 * dw)];
                }
            }
        }
        png::encode(WIDTH as u32, HEIGHT as u32, &result)
    }
}

#[test]
fn asymmetric_cover_uses_three_distinct_inputs() {
    let picture = |r| Pixels {
        width: 1,
        height: 1,
        rgb: vec![[r, 87, 123]],
    };
    let png = Panels
        .compose(&[picture(29), picture(49), picture(97)])
        .unwrap();
    for red in [29, 49, 97] {
        assert!(png.windows(3).filter(|s| *s == [red, 87, 123]).count() > 32000);
    }
    assert!(Panels.compose(&[]).is_none());
    assert!(
        Panels
            .compose(&[Pixels {
                width: 3,
                height: 5,
                rgb: vec![]
            }])
            .is_none()
    );
}
