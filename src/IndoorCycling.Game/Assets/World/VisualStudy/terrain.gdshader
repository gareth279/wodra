shader_type spatial;
render_mode cull_disabled;

uniform sampler2D grass_rock_map : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D grass_rock_normal : hint_normal, filter_linear_mipmap, repeat_enable;
uniform sampler2D grass_rock_arm : filter_linear_mipmap, repeat_enable;
uniform sampler2D soil_gravel_map : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D dryland_grass_map : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform float grass_rock_metres = 16.0;
uniform float soil_gravel_metres = 5.6;
uniform float dryland_grass_metres = 26.0;
uniform float dryland_grass_blend = 0.20;
uniform float normal_strength = 0.18;
uniform float forest_floor_weight = 0.0;
uniform float dryland_weight = 0.0;
uniform sampler2D biome_map : filter_linear, repeat_disable;
uniform bool use_biome_map = false;
uniform float canopy_contact_strength : hint_range(0.0, 1.0) = 1.0;
uniform vec4 biome_bounds = vec4(0.0, 0.0, 1.0, 1.0);
uniform bool use_surface_detail_maps = true;
uniform vec3 landscape_tint = vec3(1.0);
uniform bool study_palette = false;
uniform bool use_dryland_texture = false;
uniform bool use_dryland_grass = false;

varying vec3 world_position;
varying vec3 world_normal;

void vertex() {
	world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_normal = normalize(MODEL_NORMAL_MATRIX * NORMAL);
}

void fragment() {
	vec3 terrain_axis = normalize(world_normal);
	float slope = 1.0 - clamp(abs(terrain_axis.y), 0.0, 1.0);
	vec2 flat_position = world_position.xz;
	vec2 side_position = flat_position;
	float side_weight = 0.0;
	// Keep Low on its single, cheaper XZ sample path. Medium and High blend a
	// dominant side projection only on steep faces, rather than switching at a
	// hard slope threshold or tripling texture samples across all terrain.
	if (use_surface_detail_maps && slope > 0.24) {
		if (abs(terrain_axis.x) > abs(terrain_axis.z))
			side_position = world_position.zy;
		else
			side_position = world_position.xy;
		side_weight = smoothstep(0.24, 0.46, slope);
	}
	vec2 flat_grass_uv = flat_position / grass_rock_metres;
	vec2 flat_soil_uv = flat_position / soil_gravel_metres;
	vec3 grass_rock = texture(grass_rock_map, flat_grass_uv).rgb;
	vec3 soil_gravel = texture(soil_gravel_map, flat_soil_uv).rgb;
	float macro = texture(grass_rock_map, flat_position.yx / (grass_rock_metres * 7.1)).g;
	// Reuse channels from the already sampled terrain maps for multi-scale
	// breakup. The previous value noise expanded each terrain pixel into twelve
	// sine/hash evaluations and materially increased Compatibility GPU time.
	// The maps provide finer, filtered variation while the macro sample keeps
	// broad patches deterministic in world space.
	float broad_noise = macro;
	float patch_noise = use_surface_detail_maps ? grass_rock.r : 0.5;
	float fine_noise = use_surface_detail_maps ? soil_gravel.g : 0.5;
	vec2 grass_uv = flat_grass_uv;
	vec2 soil_uv = flat_soil_uv;
	if (side_weight > 0.001) {
		vec2 side_grass_uv = side_position / grass_rock_metres;
		vec2 side_soil_uv = side_position / soil_gravel_metres;
		grass_rock = mix(grass_rock, texture(grass_rock_map, side_grass_uv).rgb, side_weight);
		soil_gravel = mix(soil_gravel, texture(soil_gravel_map, side_soil_uv).rgb, side_weight);
		macro = mix(macro, texture(grass_rock_map, side_position.yx / (grass_rock_metres * 7.1)).g,
			side_weight);
		grass_uv = mix(flat_grass_uv, side_grass_uv, side_weight);
		soil_uv = mix(flat_soil_uv, side_soil_uv, side_weight);
	}
	float high_rock = smoothstep(0.29, 0.39, COLOR.b);
	float exposed_slope = smoothstep(0.17, 0.72, slope);
	float soil_weight = clamp(max(high_rock * 0.58, exposed_slope * 0.72) + (macro - 0.5) * 0.08,
		0.0, 0.90);
	// A forest floor needs a readable earth and leaf-litter palette. Reusing the
	// gravel tread tile here made woodland terrain read as dark stone. Use a
	// low-cost colour variation driven by the existing broad scale terrain sample.
	vec2 biome_uv = clamp((world_position.xz - biome_bounds.xy) / max(biome_bounds.zw, vec2(1.0)),
		vec2(0.0), vec2(1.0));
	vec4 mapped_biomes = use_biome_map ? texture(biome_map, biome_uv) : vec4(0.0);
	float canopy_contact = mapped_biomes.b;
	float trail_edge_blend = mapped_biomes.a;
	float forest_mask = max(forest_floor_weight, mapped_biomes.r)
		* smoothstep(0.35, 0.85, terrain_axis.y);
	vec3 forest_floor = vec3(0.0);
	if (forest_mask > 0.001) {
		float litter_variation = clamp(macro * 0.24 + grass_rock.g * 0.25
			+ broad_noise * 0.18 + patch_noise * 0.21 + fine_noise * 0.12, 0.0, 1.0);
	vec3 litter_low = study_palette ? vec3(0.55, 0.51, 0.40) : vec3(0.52, 0.48, 0.37);
	vec3 litter_high = study_palette ? vec3(0.68, 0.63, 0.49) : vec3(0.64, 0.59, 0.45);
		vec3 litter_palette = mix(litter_low, litter_high, litter_variation);
		// The woodland map carries moss, leaf litter, and small deadwood detail.
		// It was previously diluted twice (first in litter_texture, then here),
		// leaving almost all visible terrain as the generic olive grass tile.
		// Let the regional forest map read at ride distance and retain the shared
		// grass-rock sample as a restrained moss component.
		vec3 litter_texture = mix(soil_gravel * vec3(0.91, 0.86, 0.76),
			grass_rock * vec3(0.72, 0.79, 0.64), 0.38);
		// Blend the forest photo gently. Its fine twigs and grass add scale cues
		// without turning into long repeated marks across the Signal Hill slope.
		forest_floor = mix(litter_palette, litter_texture, study_palette ? 0.28 : 0.42);
		forest_floor *= (study_palette ? 1.08 : 1.02) + grass_rock.r * 0.025;
	}
	soil_weight = max(soil_weight, forest_mask);
	vec3 terrain_tint = study_palette ? vec3(0.98, 0.975, 0.96) : vec3(1.045, 1.035, 0.985);
	vec3 terrain_albedo = mix(grass_rock, soil_gravel, soil_weight);
	if (forest_mask > 0.001)
		terrain_albedo = mix(terrain_albedo, forest_floor, forest_mask);
	// OSM often has little land-cover detail outside settlements. Give mapped
	// open-country routes a broad straw/olive base, with the shared aerial map
	// retained as detail instead of allowing its dark pixels to define the biome.
	float dryland_mask = max(dryland_weight, mapped_biomes.g)
		* (1.0 - smoothstep(0.18, 0.72, slope) * 0.72);
	float dryland_variation = clamp(macro * 0.08 + broad_noise * 0.06
		+ patch_noise * 0.08 + fine_noise * 0.04 + mapped_biomes.g * 0.74, 0.0, 1.0);
		// Central Otago's dry grasses are straw and ochre over grey schist.
		// Pulling green out of the former olive palette keeps broad terrain from
		// reading as a uniformly green lawn while preserving a restrained value.
	vec3 dryland_low = study_palette ? vec3(0.50, 0.49, 0.43) : vec3(0.63, 0.59, 0.46);
	vec3 dryland_high = study_palette ? vec3(0.83, 0.73, 0.51) : vec3(0.80, 0.73, 0.55);
	vec3 dryland_base = mix(dryland_low, dryland_high, dryland_variation);
	// Keep the study dryland palette in charge of broad colour. The source
	// ground textures are quite dark and rocky; they should supply detail rather
	// than making the grassland read as bare gravel.
	vec3 dryland_detail = grass_rock;
	if (use_dryland_texture) {
		// The CC0 source is a green, rocky aerial ground tile. Warm its soil and
		// mute its moss so broad stone clusters survive inside the dryland palette.
		// The source tile is mossy and much darker than an exposed Central Otago
		// gravel shoulder. Preserve its rock pattern but lift and warm its colour
		// before using it as detail under the straw/olive biome palette.
		dryland_detail = clamp(grass_rock * vec3(0.88, 0.80, 0.62)
			+ vec3(0.12, 0.10, 0.06), vec3(0.0), vec3(1.0));
	}
	vec3 dryland_surface = mix(dryland_base, dryland_detail,
		use_dryland_texture ? (use_surface_detail_maps ? 0.20 : 0.14) : study_palette ? 0.13 : 0.17);
		dryland_surface = mix(dryland_surface, soil_gravel * vec3(1.02, 1.00, 0.95), study_palette ? 0.16 : 0.08);
	// A dry, straw-coloured CC0 grass map adds restrained surface detail to the
	// broader regional colour field. Its source is a dense close-up photograph;
	// a large world scale and modest blend keep its fibres from becoming a
	// continuous noisy blanket at cycling distance.
	if (use_dryland_grass) {
		vec3 grass_floor = texture(dryland_grass_map, flat_position / dryland_grass_metres).rgb;
		// Warm the neutral CC0 straw tile toward the ochre and gold found on
		// exposed Central Otago slopes while preserving its photographed detail.
		grass_floor = clamp(grass_floor * vec3(0.98, 0.90, 0.70)
			+ vec3(0.025, 0.016, 0.004), vec3(0.0), vec3(1.0));
		dryland_surface = mix(dryland_surface, grass_floor, dryland_grass_blend * 0.90);
	}
	// Exposed Central Otago slopes reveal schist and mineral soil between the
	// straw cover. Reuse the existing soil sample and slope normal so the layer
	// adds no extra texture fetch and remains scalable on Low.
	if (study_palette && dryland_mask > 0.001) {
		vec3 schist = clamp(soil_gravel * vec3(0.68, 0.69, 0.70)
			+ vec3(0.20, 0.19, 0.18), vec3(0.0), vec3(1.0));
		float mineral_variation = clamp(macro * 0.20 + patch_noise * 0.20 + fine_noise * 0.16
			+ (1.0 - mapped_biomes.g) * 0.44, 0.0, 1.0);
		float rough_schist_patch = smoothstep(0.48, 0.74, mineral_variation) * 0.56;
		float exposed_rock = max(rough_schist_patch,
			smoothstep(0.04, 0.43, slope)
			* (0.22 + 0.55 * smoothstep(0.27, 0.70, mineral_variation)));
		dryland_surface = mix(dryland_surface, schist, dryland_mask * exposed_rock);
	}
	terrain_albedo = mix(terrain_albedo, dryland_surface, dryland_mask);
	// The trail ribbon has fixed rideable geometry. Blend the surrounding
	// terrain into its existing gravel material for a few metres so the route
	// no longer reads as a sharply cut strip through the landscape.
	// The trail-edge mask includes a metre-scale safety band around the ribbon.
	// Mixing two thirds of the pale gravel tile into that whole band created a
	// cream outline on dark woodland and olive dryland. Let the local biome stay
	// dominant and borrow only a little of the trail's mineral colour.
	vec3 trail_edge_surface = mix(terrain_albedo,
		soil_gravel * vec3(1.02, 0.99, 0.92), study_palette ? 0.38 : 0.26);
	terrain_albedo = mix(terrain_albedo, trail_edge_surface,
		trail_edge_blend * (study_palette ? 0.60 : 0.48));
	// Two cheap world-space noise scales break up broad tile colour so low-density
	// areas stop reading as one painted plane. Low uses only the broad scale.
	float colour_breakup = (broad_noise - 0.5) * (study_palette ? 0.34 : 0.28)
		+ (patch_noise - 0.5) * (study_palette ? 0.48 : 0.40)
		+ (fine_noise - 0.5) * (study_palette ? 0.24 : 0.20);
	terrain_albedo *= 1.0 + colour_breakup * (1.0 + dryland_mask * 0.18);
	ALBEDO = terrain_albedo * terrain_tint * landscape_tint
		* (study_palette ? 1.02 + dryland_mask * 0.02 + forest_mask * 0.03 + macro * 0.04 : 0.98 + macro * 0.10);

	if (use_surface_detail_maps) {
		vec3 detail_normal = texture(grass_rock_normal, grass_uv).rgb * 2.0 - 1.0;
		vec3 world_bump = vec3(detail_normal.r, 0.0, -detail_normal.g);
		if (slope > 0.48) {
			if (abs(terrain_axis.x) > abs(terrain_axis.z))
				world_bump = vec3(0.0, detail_normal.g, detail_normal.r);
			else
				world_bump = vec3(detail_normal.r, detail_normal.g, 0.0);
		}
		NORMAL = normalize(NORMAL + mat3(VIEW_MATRIX) * world_bump * normal_strength);

		vec3 arm = texture(grass_rock_arm, grass_uv).rgb;
		ROUGHNESS = clamp(arm.g, 0.68, 1.0);
		AO = mix(1.0, arm.r, 0.28);
	} else {
		ROUGHNESS = 0.92;
		AO = 1.0;
	}
	// A small, deterministic canopy map supplies broad contact shading on the
	// Compatibility renderer, which has no usable screen-space ambient occlusion.
	// The same blue biome-map channel is sampled for both lighting and ground tint.
	if (use_biome_map) {
		float contact = canopy_contact * canopy_contact_strength;
		// Keep the low-cost canopy cue as a soft grounding shade. The former
		// 42% albedo cut combined with AO 0.68 made whole forest-floor patches
		// read as charcoal on Compatibility, especially under the broad map.
		ALBEDO *= 1.0 - contact * 0.26;
		AO = mix(AO, 0.76, contact * 0.62);
	}
}
