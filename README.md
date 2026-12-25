# Tidewake

A personal Windows launcher and overlay. Unofficial: not made by or connected to Roblox or any game's developers.

See `README.txt` for how it works.

Use it at your own risk: game and platform rules can ban accounts for macros and third-party tools.

## Releasing a new version

1. Raise the number in `src/Version.cs` (for example `11.0.0.0`).
2. Commit it to `main`, then open **Actions > Release > Run workflow**. (Pushing a matching tag such as `v11.0` works too.)

GitHub builds `Tidewake.zip` and publishes it. Installed copies pick it up the next time they open.
