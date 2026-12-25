# Vulkan 1.4 request (feature-neutral)

The existing pinned Brutal Vulkan assembly exposes `Vulkan.EnumerateInstanceVersion`
(the managed void wrapper validates the VkResult) and the physical device
`ApiVersion` property. No bindings, driver or SDK were replaced. Default (`auto`)
requests core 1.4.0 when the loader reports at least 1.4; a 1.3 loader or an
unavailable enumeration keeps the previous 1.3 request. A known older loader is
refused, not silently advertised as supported. `PLANETARY_VULKAN_API=1.3` forces
the old request for comparisons; `1.4` prefers 1.4 with the same fallback.

At actual startup the receipt prints three distinct values: loader version,
instance requested core level, physical device version, then negotiated core
level (capped by the device). The RTX-reported example 1.4.341 loader / 1.4.351
physical therefore requests core 1.4.0. This does not turn on Vulkan 1.4-only
commands or capabilities, ray tracing, NVIDIA Streamline, DLAA or DLSS.
The existing `VK_KHR_swapchain` extension and supported `FillModeNonSolid` are
unchanged, as are every shader/attachment/pipeline. CPU policy checks and build
only; no Vulkan instance/device/runtime capture executed in this lane.
