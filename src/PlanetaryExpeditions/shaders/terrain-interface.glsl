// C# vertex buffer attributes -> terrain.vert and shadow.vert inputs (in).
#define ATTR_POSITION 0
#define ATTR_NORMAL 1
#define ATTR_COLOR 2

// terrain.vert outputs (out) -> terrain.frag inputs (in). A separate link, with the same ordering.
#define VARYING_POSITION 0
#define VARYING_NORMAL 1
#define VARYING_COLOR 2

// Vulkan -> terrain.frag shadow-map resource.
#define SHADOW_MAP_SET 0
#define SHADOW_MAP_BINDING 0
