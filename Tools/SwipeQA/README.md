# Projected swipe and hold-survey policy QA

The optional **Settings → Swipe: Follow grid** control maps a completed swipe to the nearest signed +X/+Z camera projection in screen pixels. Classic swipes stay the default. An ambiguous near-diagonal gesture is ignored; unknown/degenerate camera projections fall back to the classic classifier. This test compiles the same pure production policy, without Unity or a package dependency.

Run with .NET 10: `dotnet run --project Tools/SwipeQA/SwipeQA.csproj -c Release`

The same dependency-free executable tests the single-owner hold latch for Tab/RB, neutral re-arm, stale held inputs, simultaneous edges, foreign actions, release ownership and device interruptions. The native campaign replay also exercises real camera/gesture adapters, localized settings, and modal cancellation; `CampaignPadQA` sends actual virtual keyboard/gamepad events through Unity's Input System to the held survey, including a slowed in-flight roll and camera/scene/foreground restoration. That additional check requires a licensed Unity Editor and does not claim physical touchscreen hardware compatibility.
