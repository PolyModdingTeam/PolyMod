# Sprites

A sprites file (`sprites.json` or `sprites_*.json`) gives settings for how PolyMod makes sprites. With it you can:

- change the pivot and the pixels per unit of a sprite,
- make several sprites from one texture,
- make a sprite from a vanilla game sprite,
- turn a sprite into an outline, with an optional blur.

A texture that has no entry in a sprites file still becomes a sprite, with the [default settings](textures.md#how-the-sprite-is-made).

## Format

The file is a JSON object. Each key is a **sprite name** (PolyMod changes it to lowercase). Each value is an object with these fields:

| Field | Type | Default | Description |
| --- | --- | --- | --- |
| `pixelsPerUnit` | number | The value of the origin sprite info, if it has one; else `2112` for a texture and the original value for a game sprite | How many texture pixels make one unit in the game world. A larger value makes the sprite smaller. |
| `pivot` | `[x, y]` | The pivot of the origin sprite info, if it has one; else the [preset pivot](textures.md#how-the-sprite-is-made) for a texture and the original pivot for a game sprite | The point that the sprite is positioned, rotated and scaled around, as a fraction of the sprite size. `[0, 0]` is the bottom-left corner and `[1, 1]` is the top-right corner. Values outside 0–1 are allowed. |
| `spriteOrigin` | object | none | Where the image comes from. See [Sprite origin](#sprite-origin). Without it, PolyMod uses the texture with the same name as the sprite. |
| `outline` | object | none | Changes the image into an outline. See [Making outlines](#making-outlines). |

Field names are case-sensitive.

> [!TIP]
> Unity documents pixels per unit and pivots in its [Sprite documentation](https://docs.unity3d.com/Manual/sprite/sprite-editor/use-editor.html).

### Sprite origin

| Field | Type | Default | Description |
| --- | --- | --- | --- |
| `name` | string | — | The name of the source image. For `Outer`, the case does not matter. For `Inner`, write the game sprite name with the exact case, as in the [sprite dump](debugging.md#dumping-game-data). Vanilla outlines end with `_Outline`. If no game sprite has the exact name, PolyMod uses the game sprite with the same name in a different case and writes a warning, because the exact name is better. A different case of only the `_outline` suffix gets no warning, so `weapon_sword_sfinx_outline` finds `weapon_sword_sfinx_Outline`. |
| `originType` | `"Outer"` or `"Inner"` | `"Outer"` | `Outer`: the source is a texture of a mod, by its [texture name](textures.md#texture-names). `Inner`: the source is a sprite of the game, by its sprite name. |

PolyMod makes `Outer` sprites when the game data loads, and `Inner` sprites when the start screen opens, because the game sprites are not loaded before that.

An `Outer` source must be a `.png` texture. It cannot be another entry of a sprites file. For example, if `ship_tint` is made from `ship` with an `outline`, `ship_tint_outline` cannot use `ship_tint` as its source. Use `ship` as the source of both entries.

An `Outer` source never falls back to a game sprite. If the texture does not exist, PolyMod skips the entry and does not write anything to the log. When the entry has the name of a vanilla sprite, the game then shows its own sprite, without the settings of the entry. To use a game sprite as the source, set `originType` to `Inner`.

If an `Inner` game sprite does not exist, PolyMod skips the entry and writes a warning to the log.

## Examples

Change the pivot and size of a texture:

```json
{
	"lumberhut": {
		"pixelsPerUnit": 1056,
		"pivot": [
			0.5,
			0.1
		]
	}
}
```

Use one texture for two sprites with different pivots. The texture `lancer.png` also stays available as the sprite `lancer`:

```json
{
	"lancer_head": {
		"spriteOrigin": {
			"name": "lancer"
		},
		"pivot": [
			0.5,
			0.2
		]
	}
}
```

Reuse a vanilla sprite under a new name, for example for a new improvement:

```json
{
	"mytemple": {
		"spriteOrigin": {
			"name": "temple",
			"originType": "Inner"
		}
	}
}
```

### Making outlines

Units have an outline sprite next to each body sprite, named like the sprite plus `_outline`. Instead of drawing it, let PolyMod make it from the same texture with an `outline` object:

```json
{
	"lancer_body_outline": {
		"spriteOrigin": {
			"name": "lancer_body"
		},
		"outline": {
			"thickness": 8,
			"blur": 16
		}
	}
}
```

| Field | Type | Default | Description |
| --- | --- | --- | --- |
| `thickness` | integer | `8` | How far the silhouette grows around the visible pixels of the shape, in pixels. With `0`, the silhouette has exactly the shape of the source and does not grow. |
| `color` | text or `null` | `"#FFFFFF"` | The color of the silhouette, as `#RRGGBB` or `#RRGGBBAA`. Keep white for outlines and tints that the game tints. With `null`, PolyMod does not fill a color: the image keeps its own pixels, and only the blur changes it. `thickness` is then not used. |
| `blur` | number | `32` | The radius of a Gaussian blur, in pixels. Set `0` for a hard edge with no blur. |

> [!IMPORTANT]
> The default `blur` is `32`, so an `outline` object without `blur` is blurred. Write `"blur": 0` to turn the blur off.

A pixel of the source counts as visible if its alpha is more than 2 (of 255). PolyMod fills each visible pixel with the full color, so the silhouette has no soft edges, even with `thickness` `0`. Holes in the shape stay empty: the silhouette only grows by `thickness`, so a hole closes only if it is narrower than twice the thickness.

PolyMod makes the texture larger by the thickness and by the reach of the blur, so the blur is never cut at the edge of the texture. With `thickness` `0` and `blur` `0`, the texture keeps its size. The pixels per unit stay the same, so the outline does not change size in the world. PolyMod also moves the pivot by the added pixels: the outline gets the `pivot` and `pixelsPerUnit` of its source sprite info, so it lines up with the source without extra settings.

#### Making a tint sprite

Some unit parts have a tint sprite, which the game colors with the tribe color. To make a white tint with exactly the shape of the source, set `thickness` and `blur` to `0`:

```json
{
	"unit_scoutship_tint_myskin": {
		"spriteOrigin": {
			"name": "unit_scoutship_myskin"
		},
		"outline": {
			"thickness": 0,
			"blur": 0
		}
	}
}
```

The tint covers the whole source shape. If only a part of the image should get the tribe color, draw the tint as its own `.png`.
