# SupraNova – Asset Spec (Cozy Beach biome)

Spec for building 3D assets that match the Sandcastle reference look. Reference images: `SupraNova/Reference/`
(`starter_beach.png` is the main target). Read **Global rules** first, then build the assets in the table in order.

---

## 1. Global rules (apply to every asset)

| Rule | Value |
|---|---|
| Units | 1 unit = 1 metre-ish. The beach tile is 42 × 24 units. A sandcastle tower is ~1.5 tall. |
| Axis / pivot | Y up. Pivot at the **bottom centre**, sitting at y = 0 (so it rests on the ground). |
| Shading | **Smooth normals everywhere.** No flat/faceted shading, no hard edges except where noted. |
| Colour | **Vertex colours only, no textures.** Bake the gradient into vertex colours (see each asset). |
| Material | Leave material slots empty. The project assigns `SupraNova/CozyLit` (kind: plant / foliage / rock / wood / shell). |
| Style | Soft, rounded, slightly "melted" toy-diorama look. Natural proportions, **not** cartoony or bubbly. |
| Poly budget | Listed per asset. Stay under it; these get placed hundreds of times. |
| Variants | Make the listed number of variants per asset: different silhouette, same style. |
| Format | FBX, scale 1, Y-up, apply transforms, include vertex colours, no cameras / lights. |
| Folder | `Assets/CozyBeach/Art/<Category>/` (e.g. `Art/Trees/`). Create folders as needed. |
| Naming | `SN_<Category>_<Name>_<Variant>` e.g. `SN_Tree_SoftConifer_01.fbx`. No spaces. |

### Measured palette (from the reference screenshots)
| Use | Dark / base | Light / top |
|---|---|---|
| Conifer trees | `#17300F` – `#203A14` | `#3E6422` – `#4E722A` |
| Ground-cover leaves | `#3E6A1E` | `#7FA83A` – `#96B64C` |
| Spiky sand tufts | `#5E6A3E` | `#AEB27A` – `#BCBC8A` |
| Dry grass | `#B8A458` | `#E6D890` – `#F4EEC0` |
| White blossoms | `#E8E2D2` | `#FFFFFF` |
| Orange blossoms | `#D9822A` | `#F4C850` |
| Beach rocks | `#5E5A56` – `#6E5E52` | `#7E7874` – `#847A70` |
| Coral | `#E25A44` – `#E86A4A` | `#F6A486` |
| Sea grass | `#10381C` | `#3A7636` |

Gradients run **dark at the bottom → light at the top**. Add ±5% random brightness noise between vertices so nothing looks flat.

---

## 2. Assets to build (in this order)

### A. Soft conifer tree – `SN_Tree_SoftConifer_01..08` ★ highest priority
- **Shape:** a smooth teardrop / soft cone. Widest at ~25% of its height, rounded bottom, tapering to a soft (not sharp) tip.
  2–3 gentle horizontal "tier" bulges up the trunk-less body. Slight random lumps around the outline (±10% radius).
  **No visible individual leaves**: it reads as one solid soft shape.
- **Size:** height 1.4–2.0, max radius 0.32–0.45.
- **Colour:** conifer palette, dark base → light top, the sunny side slightly lighter.
- **Budget:** ≤ 600 tris. 8 variants (vary height, width, lean ±4°, lump pattern).
- **Trunk:** short stub (height 0.25, radius 0.05, `#4A3828`) poking out below; optional.

### B. Ground-cover carpet – `SN_Plant_GroundCover_01..06`
- **Shape:** low, flat, spreading mat of **broad pointed leaves** (leaf ~0.2 long × 0.12 wide) overlapping like a carpet.
  Gentle dome: centre height 0.25, fading to 0 at the rim. Irregular outline, not a circle.
- **Size:** radius 0.5–0.8.
- **Colour:** ground-cover palette; leaf undersides 20% darker. Leaves are two-sided.
- **Budget:** ≤ 1200 tris. 6 variants.

### C. Flower cluster – `SN_Plant_Flowers_White_01..04`, `SN_Plant_Flowers_Orange_01..04`
- **Shape:** a small ground-cover base (radius 0.3) with 5–8 tight **clusters of tiny round blossoms** (each blossom a
  6–8-sided ball, radius 0.03–0.06; 6–12 per cluster) sitting on top.
- **Colour:** base = ground-cover palette, blossoms = white or orange palette (one colour per asset).
- **Budget:** ≤ 1500 tris. 4 variants each colour.

### D. Spiky sand tuft – `SN_Plant_SpikeTuft_01..04`
- **Shape:** star-shaped clump of 25–35 **stiff, straight, narrow blades** radiating from one point, leaning 20–70°
  outward. Blade 0.3–0.5 long, 0.05 wide at the base, tapering to a point. Very slight droop.
- **Colour:** tuft palette, base → tip.
- **Budget:** ≤ 500 tris. 4 variants.

### E. Dry grass – `SN_Plant_DryGrass_01..03`
- **Shape:** upright clump of 50 thin blades, 0.45–0.8 tall, leaning 5–35°, tips drooping.
- **Colour:** dry-grass palette. **Budget:** ≤ 800 tris. 3 variants.

### F. Beach rocks – `SN_Rock_Boulder_01..06`, `SN_Rock_Medium_01..06`, `SN_Rock_Pebble_01..06`
- **Shape:** natural rounded rocks with a few soft flat facets (like worn sandstone / basalt). No sharp spikes.
  Boulder ~1.2 wide × 0.8 tall; medium ~0.5 wide; pebble ~0.12 wide, flattened (height 50% of width).
- **Colour:** rock palette, very subtle 2-tone strata bands.
- **Budget:** boulder ≤ 800, medium ≤ 300, pebble ≤ 60 tris. 6 variants each.

### G. Coral – `SN_Coral_Branch_01..04`, `SN_Coral_Brain_01..03`
- **Branch coral:** 5–10 thin forking branches (radius 0.04–0.07), 0.25–0.55 tall, each ending in a small round tip.
- **Brain coral:** a squashed lumpy ball, 0.35 wide × 0.22 tall, with shallow wavy grooves.
- **Colour:** coral palette. **Budget:** ≤ 900 tris each. Variants as listed.

### H. Sea grass – `SN_Sea_Grass_01..04`
- **Shape:** spiky tuft of 40–50 thin blades, 0.2–0.5 tall, leaning 5–45°. **Colour:** sea-grass palette. ≤ 700 tris.

---

## 3. How they get placed (for reference, so silhouettes work in groups)
The builder places these with ecology rules, not by hand:
- **Trees** in clusters of 2–8 in the forest core, larger in the middle of a cluster.
- **Ground cover** everywhere under the forest, densest in a band along the forest edge.
- **Flowers** in single-colour clumps of 2–4 along the forest edge. **Dry grass** just outside the edge.
- **Spiky tufts** in small groups on open sand, thinning out away from the forest.
- **Rocks** in families: 1 boulder + 2–5 mediums leaning on it + pebbles fading out to ~2.5 units.
- **Coral / sea grass** in patches and sheltering around underwater rocks.

So each asset must look good **overlapping its neighbours**: avoid flat bottoms that show, and avoid strong silhouettes that repeat.

---

## 4. Acceptance checklist (tick before handing back)
- [ ] Pivot bottom-centre at y = 0, Y-up, scale 1.
- [ ] Smooth normals, vertex colours present, no textures, no materials embedded.
- [ ] Under the poly budget.
- [ ] Correct folder and naming; variant count complete.
- [ ] A screenshot of all variants side by side saved to `SupraNova/Handoff/screens/<asset>.png`.
