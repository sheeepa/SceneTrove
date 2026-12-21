//! Original diagrammatic previews for the synthetic night-street dataset.
const W: usize = 360;
const H: usize = 240;
type Color = [u8; 3];
const INK: Color = [19, 30, 44];
const STEEL: Color = [51, 72, 84];
const EDGE: Color = [144, 177, 181];
const WARM: Color = [255, 193, 102];
const LIGHT: Color = [255, 243, 193];
fn mix(a: Color, b: Color, t: f32) -> Color {
    std::array::from_fn(|i| (a[i] as f32 + (b[i] as f32 - a[i] as f32) * t.clamp(0., 1.)) as u8)
}
struct Canvas(Vec<Color>);
impl Canvas {
    fn scene(index: usize) -> Self {
        let sky = [[51, 85, 116], [64, 89, 100], [92, 81, 106], [41, 89, 104]][index % 4];
        let mut p = Self(vec![INK; W * H]);
        for y in 0..H {
            for x in 0..W {
                let dx = (x as f32 - 180.) / 180.;
                let t = y as f32 / 180.;
                let c = if y < 179 {
                    mix([14, 27, 47], sky, 0.33 + t * 0.74 - dx * dx * 0.3)
                } else {
                    mix(sky, [14, 27, 47], 0.37 + (t - 1.) * 1.55 + dx * dx * 0.18)
                };
                p.0[y * W + x] = c;
            }
        }
        let mut seed = index as u32 + 11;
        let mut next = |max: i32| {
            seed = seed.wrapping_mul(1664525).wrapping_add(1013904223);
            ((seed >> 8) % max as u32) as i32
        };
        for i in 0..20 {
            let x = i * 19;
            let h = 24 + next(57);
            p.rect(x, 179 - h, x + 18 + next(5), 179, mix(sky, INK, 0.32));
            for j in 0..h / 10 {
                for k in [3, 10] {
                    if next(4) == 0 {
                        p.rect(
                            x + k,
                            182 - h + j * 10,
                            x + k + 3,
                            186 - h + j * 10,
                            mix(sky, WARM, 0.46),
                        );
                    }
                }
            }
        }
        for _ in 0..230 {
            let x = next(360);
            let y = next(240);
            if y < 179 {
                p.line(
                    (x, y),
                    (x - 1, y + 4),
                    1,
                    mix(p.0[(y * 360 + x) as usize], EDGE, 0.14),
                );
            } else {
                p.rect(x, y, x + next(20), y + 1, mix(sky, INK, 0.28));
            }
        }
        p.ellipse(181, 204, 94, 9, INK);
        p
    }
    fn rect(&mut self, x: i32, y: i32, r: i32, b: i32, c: Color) {
        for j in y.max(0)..b.min(H as i32) {
            for i in x.max(0)..r.min(W as i32) {
                self.0[j as usize * W + i as usize] = c;
            }
        }
    }
    fn line(&mut self, (x, y): (i32, i32), (r, b): (i32, i32), w: i32, c: Color) {
        let steps = (x - r).abs().max((y - b).abs()).max(1);
        for t in 0..=steps {
            let a = x + (r - x) * t / steps - w / 2;
            let z = y + (b - y) * t / steps - w / 2;
            self.rect(a, z, a + w, z + w, c);
        }
    }
    fn ellipse(&mut self, x: i32, y: i32, w: i32, h: i32, c: Color) {
        for j in -h..=h {
            let r = (w as f32 * (1. - (j as f32 / h as f32).powi(2)).sqrt()) as i32;
            self.rect(x - r, y + j, x + r + 1, y + j + 1, c);
        }
    }
    fn glow(&mut self, x: i32, y: i32, r: i32, c: Color) {
        for j in (y - r).max(0)..(y + r).min(H as i32) {
            for i in (x - r).max(0)..(x + r).min(W as i32) {
                let d = (((x - i).pow(2) + (y - j).pow(2)) as f32).sqrt() / r as f32;
                let px = &mut self.0[(j * W as i32 + i) as usize];
                *px = mix(*px, c, 0.86 * (1. - d).max(0.).powi(2));
            }
        }
    }
    fn post(&mut self, x: i32, y: i32, b: i32) {
        self.rect(x - 5, y, x + 5, b, INK);
        self.rect(x - 3, y, x - 1, b, STEEL);
        self.rect(x + 2, y, x + 3, b, EDGE);
        self.rect(x - 8, b - 19, x + 8, b, INK);
        self.rect(x - 10, b - 4, x + 10, b + 2, INK);
        self.rect(x - 8, b - 18, x + 8, b - 16, STEEL);
    }
    fn lantern(&mut self, x: i32, y: i32) {
        self.glow(x, y, 85, WARM);
        self.ellipse(x, y - 27, 4, 6, INK);
        for j in 0..12 {
            self.rect(x - j * 2, y - 23 + j, x + j * 2 + 1, y - 22 + j, INK);
        }
        for j in 0..29 {
            let r = 17 - j / 5;
            self.rect(x - r, y - 11 + j, x + r, y - 10 + j, INK);
            self.rect(
                x - r + 3,
                y - 11 + j,
                x + r - 3,
                y - 10 + j,
                mix(LIGHT, WARM, (j as f32 - 14.).abs() / 14.),
            );
        }
        self.rect(x - 1, y - 11, x + 1, y + 18, STEEL);
        self.rect(x - 14, y + 17, x + 14, y + 21, INK);
        self.rect(x - 7, y + 21, x + 7, y + 25, STEEL);
        self.rect(x - 21, y - 13, x + 21, y - 11, EDGE);
    }
    fn lamp(&mut self, i: usize) {
        if i == 4 {
            self.lantern(180, 120);
            return;
        }
        self.glow(180, 195, 52, WARM);
        if i == 1 {
            self.post(155, 36, 202);
            self.line((155, 48), (214, 48), 5, INK);
            self.line((155, 95), (193, 48), 4, INK);
            self.line((155, 45), (214, 45), 1, EDGE);
            self.lantern(210, 75);
        } else {
            self.post(180, 62, 202);
            for y in [85, 89, 161, 165] {
                self.rect(173, y, 187, y + 2, WARM);
            }
            if i == 2 {
                self.line((140, 93), (220, 93), 6, INK);
                self.lantern(140, 71);
                self.lantern(220, 71);
            }
            self.lantern(180, 48);
        }
    }
    fn bench(&mut self, x: i32, y: i32) {
        for left in [x + 8, x + 98] {
            self.post(left, y - 26, y + 25);
        }
        for row in [-28, -19, -10, 0, 8] {
            let j = y + row;
            self.rect(x, j, x + 109, j + 7, INK);
            self.rect(x, j, x + 109, j + 5, [169, 99, 58]);
            self.rect(x, j, x + 109, j + 1, WARM);
        }
    }
    fn shelter(&mut self) {
        self.rect(64, 75, 290, 192, [51, 86, 101]);
        for x in [70, 135, 200, 265] {
            self.line((x, 162), (x + 25, 89), 3, [72, 109, 122]);
            self.line((x + 8, 162), (x + 33, 89), 1, [72, 109, 122]);
        }
        for x in [68, 181, 285] {
            self.post(x, 67, 200);
        }
        self.rect(48, 53, 308, 76, INK);
        self.rect(48, 53, 308, 57, EDGE);
        self.rect(51, 64, 306, 69, [43, 69, 76]);
        for x in [103, 176, 249] {
            self.glow(x, 78, 60, WARM);
            self.rect(x - 25, 75, x + 26, 78, LIGHT);
        }
        self.rect(211, 87, 263, 169, INK);
        self.rect(215, 91, 259, 165, [218, 230, 204]);
        self.rect(216, 92, 258, 104, [209, 78, 47]);
        for y in (112..158).step_by(7) {
            self.rect(221, y, 252, y + 2, STEEL);
        }
        self.bench(86, 169);
    }
    fn prop(&mut self, i: usize) {
        match i {
            5 => self.bench(125, 171),
            6 => {
                self.post(180, 68, 202);
                self.ellipse(180, 69, 40, 40, INK);
                self.ellipse(180, 69, 37, 37, [191, 61, 43]);
                self.rect(152, 62, 208, 76, LIGHT);
            }
            7 => {
                self.post(180, 106, 202);
                self.rect(157, 29, 203, 130, INK);
                for (y, c) in [(49, [255, 96, 64]), (79, [70, 71, 60]), (109, [31, 72, 62])] {
                    self.ellipse(180, y, 13, 13, c);
                }
                self.glow(180, 49, 56, [255, 89, 46]);
            }
            8 => {
                self.rect(148, 107, 211, 199, INK);
                self.rect(153, 111, 207, 191, STEEL);
                for x in (158..205).step_by(8) {
                    self.rect(x, 120, x + 3, 185, INK);
                }
                self.rect(142, 99, 217, 113, [35, 56, 62]);
                self.rect(142, 98, 217, 101, EDGE);
            }
            9 => {
                self.post(180, 54, 201);
                self.rect(125, 42, 235, 84, INK);
                self.rect(128, 45, 232, 81, [44, 117, 121]);
                self.line((147, 63), (209, 63), 4, LIGHT);
                self.line((196, 53), (209, 63), 4, LIGHT);
                self.line((196, 73), (209, 63), 4, LIGHT);
            }
            _ => {
                for x in [104, 180, 256] {
                    self.post(x, 134, 202);
                    self.rect(x - 6, 145, x + 7, 154, WARM);
                }
            }
        }
    }
}
pub fn preview(index: usize) -> Vec<[u8; 3]> {
    let mut c = Canvas::scene(index);
    match index {
        0..=2 | 4 => c.lamp(index),
        3 => c.shelter(),
        _ => c.prop(index),
    }
    c.0
}
