# OneClient HUD research for Machy

Polyfrost's [OneClient announcement](https://github.com/Polyfrost/website/blob/9a004556a984d4360d6c60c512b48d00e89669d3/apps/website/src/content/blog/oneclient-announcement.mdx) describes a shared HUD editor powered by OneConfig. The screenshots show the OneClient experience. The source links below cover additional capabilities of related projects. Availability depends on the build and installed mods.

| Evidence | What it shows | Useful Machy equivalent |
| --- | --- | --- |
| [OneClient editor](https://github.com/Polyfrost/website/blob/9a004556a984d4360d6c60c512b48d00e89669d3/apps/website/public/media/blog/oneclient-announcement/hud-editor.jpg) | Searchable preview tiles, categories including Player and World & Server, local time, FPS, frame time, memory, ping, clicks per second and movement inputs | Use actual widget controls with sample data in Add HUD. Group by device, input and session as the catalog grows. |
| [OneClient designer](https://github.com/Polyfrost/website/blob/9a004556a984d4360d6c60c512b48d00e89669d3/apps/website/public/media/blog/oneclient-announcement/hud-designer.jpg) | Corner resize, dimensions, alignment, gaps, per-side padding, font family, size, weight, case and text alignment | Keep scale separate from information density. Offer typography and spacing presets with previews before exposing per-side adjustments. |
| [OneConfig layout and style settings](https://github.com/Polyfrost/OneConfig/tree/f75edc3f02035431a462a9b1e7ceda4e360a835a/modules/internal/src/main/kotlin/org/polyfrost/oneconfig/internal/ui/hud/screens/sections) | Locking, scale, fixed dimensions, growth anchors, background, shadow, corner radius, border color and width | Start with solid or glass backgrounds and a theme accent outline. Edge anchors would let an expanding player grow away from screen edges. |
| [EvergreenHUD widgets](https://github.com/Polyfrost/EvergreenHUD/tree/ed11dbe824a233846c945311fee0e89d8aa44222/src/main/kotlin/org/polyfrost/evergreenhud/client/hud) | Clock, battery, real-world weather, media, playtime, keystrokes, custom text and images | Add local time, Windows power and optional city weather. A session timer using Machy's opt-in playtime tracking is a good next candidate. |

## Boundaries for Machy

- Desktop overlays use Windows services. Label CPU and RAM as system statistics. FPS, frame times and server ping need reliable, supported game telemetry. Launcher rendering speed or a network probe would misrepresent them.
- Keep previews offline. For weather, use only a manually saved city. Avoid automatic IP location. See the [widget guide](guide.md#desktop-hud-editor) for configuration and visibility.
- Test long titles, localized dates, mixed display scaling, Reduce motion and light, dark and Mono themes when adding more styling controls.
