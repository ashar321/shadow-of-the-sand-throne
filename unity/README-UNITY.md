# Shadow of the Sand Throne - Unity build

A Nova Studio game. Unity 2022.3.62f1 (LTS), Android, landscape.
Package: com.novastudio.shadowofthesandthrone

## Controls
- Swipe / hold-drag left side: run
- Swipe up: jump - Swipe down: crouch/slide
- Tap: attack - Long-press behind a guard: silent takedown
- Two-finger tap: sand rewind
- Run at a gold-chevron wall holding toward it: WALL RUN, swipe up to leap off
- Buttons: ATTACK, JUMP, BLOCK (hold), REWIND

## Build on GitHub (GameCI)
Unity needs a license in CI. One-time setup:
1. Create a free Unity account at unity.com (Personal license).
2. Add `.github/workflows/unity-activation.yml` to the repo (manual, like the
   build workflow), run it from the Actions tab, download the
   UnityActivationFile artifact (.alf file inside).
3. Go to license.unity3d.com/manual, sign in, upload the .alf, choose
   Unity Personal, download the .ulf license file.
4. In repo Settings > Secrets and variables > Actions, add:
   - UNITY_LICENSE  = full contents of the .ulf file
   - UNITY_EMAIL    = your Unity account email
   - UNITY_PASSWORD = your Unity account password
5. Add `.github/workflows/unity-build.yml`, push or run it manually.
   The APK appears as the ShadowOfTheSandThrone-Unity-APK artifact.

Never commit the .ulf contents or password to the repo - secrets only.
