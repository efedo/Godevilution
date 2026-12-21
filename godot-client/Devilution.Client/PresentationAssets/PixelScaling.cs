using Devilution.Client.Protocol;

namespace Devilution.Client.PresentationAssets;

/**
 * Pixel-art scaling for Classic's frame and the Debug world zoom (ClientScalingFilter). The shader code samples whole
 * source texels through a caller-defined scaled_fetch(ivec2) and filters them for the screen pixel's footprint, which
 * fwidth gives in source texels:
 * - Sharp (area sampling): the screen pixel averages the texels it covers, weighted by the covered area. Enlarged, a
 *   pixel inside one texel shows that texel exactly and only the pixel straddling an edge blends, so every texel stays
 *   the same width at any factor, with no blur and no uneven-pixel shimmer.
 * - Nearest repeats texels when enlarging; Smooth blends the four nearest texels (bilinear) when enlarging.
 * - Shrinking (footprint over one texel) area-samples in every mode, up to 4x4 texels, so no texel is dropped.
 */
internal static class PixelScaling
{
    /** The shader's scaled_filter mode values. */
    internal static int Mode(ClientScalingFilter filter) => filter switch {
        ClientScalingFilter.Nearest => 1,
        ClientScalingFilter.Smooth => 2,
        _ => 0,
    };

    /**
     * Needs `vec4 scaled_fetch(sampler2D source, ivec2 texel)` declared before it; the texel is already clamped. The
     * caller passes its TEXTURE, since built-ins are only visible in the stage functions.
     */
    internal const string FilterShader = """
        uniform int scaled_filter = 0;

        vec4 scaled_texel(sampler2D source, ivec2 texel, ivec2 size) { return scaled_fetch(source, clamp(texel, ivec2(0), size - ivec2(1))); }

        vec4 scaled_sample(sampler2D source, vec2 uv, ivec2 size, vec2 footprint) {
            vec2 p = uv * vec2(size);
            vec2 d = max(footprint, vec2(1.0 / 64.0));
            bool enlarging = max(d.x, d.y) <= 1.0;
            if (enlarging && scaled_filter == 1) return scaled_texel(source, ivec2(floor(p)), size);
            if (enlarging && scaled_filter == 2) {
                vec2 q = p - 0.5;
                ivec2 b = ivec2(floor(q));
                vec2 f = q - floor(q);
                return mix(mix(scaled_texel(source, b, size), scaled_texel(source, b + ivec2(1, 0), size), f.x),
                    mix(scaled_texel(source, b + ivec2(0, 1), size), scaled_texel(source, b + ivec2(1, 1), size), f.x), f.y);
            }
            // Area sampling over the footprint [p - d/2, p + d/2], at most 4x4 texels.
            vec2 lo = p - d * 0.5;
            vec2 hi = p + d * 0.5;
            ivec2 first = ivec2(floor(lo));
            vec4 sum = vec4(0.0);
            float total = 0.0;
            for (int j = 0; j < 4; j++) {
                float y0 = float(first.y + j);
                float wy = min(hi.y, y0 + 1.0) - max(lo.y, y0);
                if (wy <= 0.0) continue;
                for (int i = 0; i < 4; i++) {
                    float x0 = float(first.x + i);
                    float wx = min(hi.x, x0 + 1.0) - max(lo.x, x0);
                    if (wx <= 0.0) continue;
                    sum += scaled_texel(source, first + ivec2(i, j), size) * (wx * wy);
                    total += wx * wy;
                }
            }
            return total > 0.0 ? sum / total : scaled_texel(source, ivec2(floor(p)), size);
        }
        """;

    /** Classic's presenter: the root viewport's 640x480 frame drawn onto the window. */
    internal const string FrameShader = "shader_type canvas_item;\nrender_mode blend_disabled;\n"
        + "vec4 scaled_fetch(sampler2D source, ivec2 texel) { return vec4(texelFetch(source, texel, 0).rgb, 1.0); }\n"
        + FilterShader + """

        void fragment() {
            vec2 p = UV * vec2(textureSize(TEXTURE, 0));
            COLOR = scaled_sample(TEXTURE, UV, textureSize(TEXTURE, 0), fwidth(p));
        }
        """;
}
