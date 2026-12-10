# SupraNova – Art Direction (applies to ALL assets)

> **No external assets.** Supraj's decision (Dec 10, 2026): no Asset Store packs, no imported/Blender models.
> Everything — terrain, trees, rocks, castles, huts, props, water, flames — is generated in code
> (procedural meshes in Editor scripts + hand-written URP shaders). Push realism through procedural detail.

These rules apply to the CozyBeach scene **and every future asset**, including the planned
Thronefall-style wave-defense game (castles, walls, towers, units, enemies, terrain, UI props).

## Shape language (updated Dec 10: semi-realistic, as close to the Sandcastle reference as possible)
- **Stylized-realistic, not cartoony.** Natural proportions and silhouettes; soft and smooth (no flat/faceted
  shading, smooth normals everywhere) but NOT inflated, bubbly or toy-like.
- Trees: slim trunks with ring segments and vertical bark grain; palms with layered, drooping fronds made of many
  thin leaflets; pines with tiers of drooping needle branches. Shrubs are clumps of many small leaves, not blobs.
  Grass is many thin curved blades with dry tips. Foliage uses two-sided geometry (or alpha cutout cards) with
  softened, spherified normals and backlit translucency.
- Rocks: natural shapes with soft planar breaks, strata and noise displacement; normal-mapped surface detail and
  roughness variation. Large sandstone formations along the back, dark grey boulders in/near the water.
- Built pieces (castles, huts, piers) keep gently rounded edges but realistic proportions.

## Materials & surface detail
- Smooth PBR-style look: soft wrap diffuse, gentle specular, procedural albedo + normal noise on everything
  (sand, rocks, wood, plants, props). Sand gets fine darker speckle grains.
- Natural colour gradients: dry creamy sand (#F3DDB0 family) -> damp -> dark wet band at the waterline,
  dark wet-sand patches, rounded sand ridges / sandbars cutting into the shallows.
- Palette: warm, natural, slightly greyed tones (no saturated toy colours on props); flowers muted pink/purple/yellow/white.
- PBR detail: wind-blown sand ripples + fine grain normal detail on sand, wet-sand darkening near the water,
  rock pores/roughness variation, bark grain.
- (Former rule) Pastel palette: Greens for shrubs and pines with pink, purple, yellow and white flowers.

## Water
- Glass-like shallow ocean water: clear aqua shallows (sand visible, refraction) -> vivid turquoise -> teal/blue.
- A slow, noise-driven drift toward a subtle **green** tint so the water feels alive.
- Smooth rippled glass (no facets), glossy specular, sparkles on wave crests, animated caustics on the sand below.
- Soft **white foam** along the whole shoreline and as rings around rocks / objects in the water,
  with gentle ripple rings spreading outward.

## Lighting, shadows & atmosphere
- Day: fairly low warm sun -> long, soft-edged shadows. Shadows are **warm brown-orange and lifted**, never black
  or blue-grey. Strong contact darkening / AO where objects meet the sand (SSAO + soft contact-shadow blobs),
  soft dappled shadows from trees and shrubs. Soft shadows, 4 cascades, high-res shadow map.
- Soft lavender / pink rim (back) light opposite the warm key.
- Light, cozy warm distance fog fading far edges into a peach-tan haze (day and dusk). Never dense.
- **Dusk:** deep warm amber-orange key, soft warm horizon fill, cool ambient in the shadows. Cozy, not gloomy.
- **Night:** deep navy-blue scene, small warm torch / lantern lights with orange flame glow and ember sparkles,
  **bioluminescent water**: shoreline foam and wave edges glow electric cyan-blue with soft bloom and sparkle
  points; the rest of the water stays dark blue.
- Post: neutral tonemapping, gentle bloom, a bit more contrast and saturation, slight warm grade, soft vignette.

## Anti-aliasing & procedural detail (no square artifacts)
- Never fill whole floor() hash cells with colour: speckles, sparkles and grains are soft round dots
  (distance to a jittered cell centre + smoothstep, edge width from fwidth), on rotated / jittered UVs so no grid shows.
- Sparkles are small soft points that twinkle over time and fade with distance and grazing view angle.
- Every generated Texture2D uses Bilinear/Trilinear filtering, mipmaps where sampled in 3D, anisoLevel >= 4.
- MSAA 4x on the URP asset plus SMAA (High) on the camera.

## Composition
- Diorama tile with a soft rounded rim on a muted warm background; high three-quarter camera from the front-left.
- Dense, natural prop scatter along the shoreline: shells, starfish, driftwood, pebbles, rocks, lanterns,
  wooden plank piers / boardwalks, small beach huts, ducks, seaweed and coral under the shallow water.

## Implementation notes (CozyBeach)
- Shaders: Assets/CozyBeach/Shaders/CozyLit.shader (props / sand), CozyWaterHLSL.shader (water), ContactShadow.shader.
- Lighting modes: "Lighting Mode" object (CozyLightingMode component) or menu SupraNova > Lighting > Day / Dusk / Night.
- Rebuild: SupraNova > Build Cozy Beach Scene (also renders Preview/cozy_beach_preview.png, _dusk.png, _night.png).

## v3.4 realism notes (code-built)
- Palms: natural greens from yellow-green to deep green, colour varies per frond; wide, overlapping, smoothly
  tapered leaflets (no comb look); yellow-green backlit translucency; per-vertex colour variation.
- Pines: light, fresh greens; no dark core strip.
- Day water: clear turquoise with sand visible below; no blotchy glare — caustics thin and tinted, specular and
  sparkle weaker in the shallows and clamped, bloom threshold 1.15 with clamp.
- Sand: warm, rich golden tones (never washed out); ripples visible at diorama scale (strong normals, darker troughs).
- Night: ripple foam is soft, irregular and broken (no concentric target rings); torch flames are layered,
  tapered, flickering additive flames with a hot core.
- Sandcastles: wet packed sand — irregular noisy towers, flared wet bases, drips from the top, crenellated rims.
- Huts: individual weathered planks, corner posts, thatch made of many straw strands, wear in colour.
- Rocks: crisp planar breaks and strata ledges with colour banding; not blobby.
