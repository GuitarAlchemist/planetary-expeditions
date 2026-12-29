// BRIQUE-SITE S3, large ripples: slope of the height read in the photo, at SITE_RIPPLE_SCALE times that height.
// Near the camera the mesh carries the same height for its outline and shadows, but its normals must not, or the
// ripples would count twice. Include after s2-couleur.glsl.
vec2 largeRipples(vec2 p, SiteRead s)
{
    vec2 uv = p / (2.0 * SITE_HALF) + 0.5;
    float t = 1.0 / float(textureSize(siteTone, 0).x), metres = 2.0 * SITE_HALF * t * 2.0;
    return s.inside * SITE_RIPPLE_SCALE * vec2(texture(siteTone, SITE_AT(uv + vec2(t, 0.0))).b - texture(siteTone, SITE_AT(uv - vec2(t, 0.0))).b,
                                               texture(siteTone, SITE_AT(uv + vec2(0.0, t))).b - texture(siteTone, SITE_AT(uv - vec2(0.0, t))).b) / metres;
}
