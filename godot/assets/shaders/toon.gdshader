// Hyrax Defender toon look: soft two-tone light, shadows tinted cool blue-grey instead of
// going black, a warm rim light, optional vertex colours and (triplanar) textures.
// Unity has the same model in Assets/Shaders/Toon.shader.
shader_type spatial;
render_mode depth_draw_opaque, cull_back;

uniform vec4 albedo : source_color = vec4(1.0);
uniform sampler2D albedo_texture : source_color, filter_linear_mipmap_anisotropic, repeat_enable, hint_default_white;
uniform bool use_vertex_color = false;
uniform bool triplanar = false;
uniform bool flat_shading = false;
uniform vec3 uv_scale = vec3(1.0);
uniform vec4 shadow_tint : source_color = vec4(0.64, 0.68, 0.84, 1.0);
uniform float shadow_light = 0.5;
uniform float band_softness = 0.15;
uniform float rim_strength = 0.35;
uniform vec4 emission : source_color = vec4(0.0, 0.0, 0.0, 1.0);

varying vec3 world_pos;
varying vec3 world_normal;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	vec4 tex;
	if (triplanar) {
		vec3 w = pow(abs(world_normal), vec3(4.0));
		w /= (w.x + w.y + w.z);
		vec3 p = world_pos * uv_scale;
		tex = texture(albedo_texture, p.zy) * w.x + texture(albedo_texture, p.xz) * w.y + texture(albedo_texture, p.xy) * w.z;
	} else {
		tex = texture(albedo_texture, UV * uv_scale.xy);
	}
	vec3 c = albedo.rgb * tex.rgb;
	if (use_vertex_color) {
		c *= COLOR.rgb;
	}
	ALBEDO = c;
	if (flat_shading) {
		NORMAL = normalize(cross(dFdy(VERTEX), dFdx(VERTEX)));
		if (dot(NORMAL, VIEW) < 0.0) {
			NORMAL = -NORMAL;
		}
	}
	ROUGHNESS = 1.0;
	SPECULAR = 0.0;
	EMISSION = emission.rgb;
}

void light() {
	if (!LIGHT_IS_DIRECTIONAL) {
		// Point lights fade with distance; the banded shadow fill is only for the sun (else it lights whole screen tiles).
		DIFFUSE_LIGHT += LIGHT_COLOR * ATTENUATION * max(dot(NORMAL, LIGHT), 0.0) / PI;
	} else {
		float ndl = dot(NORMAL, LIGHT);
		float lit = smoothstep(0.0, band_softness, ndl) * smoothstep(0.2, 0.6, ATTENUATION);
		vec3 shade = mix(shadow_tint.rgb * shadow_light, vec3(1.0), lit);
		DIFFUSE_LIGHT += LIGHT_COLOR * shade / PI;
		float rim = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 3.0);
		DIFFUSE_LIGHT += LIGHT_COLOR * rim * rim_strength * lit / PI;
	}
}

