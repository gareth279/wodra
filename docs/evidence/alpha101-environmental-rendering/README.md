# Alpha.101 environmental rendering evidence

The current review checkpoint combines the shared environment rollout on all nine playable routes with the Alpha.101 rider/bike visual pilot. It remains a draft PR and is not release-ready. The P620 Medium matrix met the 60 FPS p95 budget on all nine routes. UHD 630 Low misses 30 FPS p95 at 1080p on Signal Hill Big Easy; the 720p Signal Hill fallback met the target. The combined production camera review also has one unresolved centering failure compared with a passing Alpha.100 control.

Read the [combined route and rider review handoff](combined-route-rider-handoff.md) for root-cause findings, classification rules, complete performance matrices, licenses and validation results.

## Nine-route review

- [Alpha.100 versus combined Alpha.101, P620 Medium](nine-route-alpha100-vs-combined-alpha101-p620-medium.jpg)
- [Low versus Medium rider-camera comparison](pilot-low-vs-medium-final-rider-camera.jpg) — Low is Intel UHD 630 Mobile/Vulkan; Medium is Quadro P620 Compatibility/OpenGL3.

## Woodland and dryland pilot evidence

Each earlier four-pass sheet shows six matched locations across Alpha.100 and three Alpha.101 passes. Source screenshots are 1920×1080 and timed traversal capture was separate.

### Signal Hill Big Easy MTB

- [Four-pass rider-camera comparison](signal-hill-four-pass-medium-rider-camera.jpg)
- [Low versus Medium, HUD-free](signal-hill-low-vs-medium-hud-free.jpg)
- [Scenery and vegetation details](signal-hill-medium-detail-and-scenery.jpg)

### Otago Central Rail Trail

- [Four-pass rider-camera comparison](central-rail-trail-four-pass-medium-rider-camera.jpg)
- [Low versus Medium, HUD-free](central-rail-trail-low-vs-medium-hud-free.jpg)
- [Scenery and vegetation details](central-rail-trail-medium-detail-and-scenery.jpg)

Full-resolution captures, benchmark runs, regression logs and the external investigation report are retained in `D:\wodra_dev\investigation\wodra-alpha-101-vegetation\review-candidate-2026-12-31\`. No 30–60 second traversal video was captured.
