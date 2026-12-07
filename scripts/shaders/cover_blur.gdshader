shader_type canvas_item;

// Blurs a small cover image that is stretched behind a map card's text

uniform float offset : hint_range(0.0, 50.0) = 1.6;
uniform int rings : hint_range(1, 10) = 4;

varying vec4 v_modulate;

void vertex() {
	v_modulate = COLOR;
}

void fragment() {
	vec4 sum = texture(TEXTURE, UV) * 4.0;

	for (int i = 1; i <= rings; i++) {
		vec2 reach = offset * float(i) * TEXTURE_PIXEL_SIZE;

		sum += texture(TEXTURE, UV + reach);
		sum += texture(TEXTURE, UV - reach);
		sum += texture(TEXTURE, UV + vec2(reach.x, -reach.y));
		sum += texture(TEXTURE, UV + vec2(-reach.x, reach.y));
	}

	COLOR = sum / float(4 + rings * 4) * v_modulate;
}
