# Shadow Thief — Step 1: Shadows + Movement

Portrait Android puzzle-stealth, Unity 2022.3.62f1, plain 2D built-in
pipeline (no URP, no external packages). Placeholder shapes only.

## What Step 1 includes
- Moon slider (-70..+70 deg) rotates every pillar's shadow live.
- Shadow = polygon from pillar base + moon angle + fixed length (4.2).
  The SAME polygon is drawn as a mesh and used for point-in-polygon
  collision. No visual/URP shadows.
- Tap to move in a straight line at 3 units/sec; a new tap redirects.
  Taps on UI never move the thief. Pillars block movement (slide-around).
- Start and gem platforms are always safe.
- In light > 0.5s = CAUGHT overlay + Retry. Warning ring (yellow->red)
  while exposed; timer resets in shadow.
- Reach the gem = GEM STOLEN overlay with time + moon moves.
- One moon move counted per slider drag + release that changes angle.
- HUD: moves / time / moon angle. Safe-area aware slider panel.
- One test level (LevelData.CreateTestLevel), verified solvable by grid
  BFS over position x moon angle (pure-shadow route exists).

## Not yet (later steps, waiting for OK)
Guard + torch, menus/pause/stars, 10 levels, coins/shop/daily,
AdService/AnalyticsService dummies, art + audio, store pack.

## Build
GitHub Actions (GameCI) with UNITY_LICENSE / UNITY_EMAIL /
UNITY_PASSWORD secrets. Workflow: .github/workflows/shadow-thief-build.yml
(added manually — GitHub App cannot push workflow files).
Artifact: ShadowThief-APK.
