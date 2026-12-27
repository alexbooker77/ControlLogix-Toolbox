# Beta development branch

This branch powers the Logix Toolbox **Beta** installer and Beta-only in-app updates.

- Merged changes to `beta` automatically produce a GitHub **prerelease** `v0.5.0-beta.N` once the Windows build passes.
- Beta and Stable have separate installation identities, folders and optional SDK workers.
- **Do not publish a new Stable release automatically.** The maintainer must test a specific Beta, then deliberately run the **Promote tested Beta to Stable** GitHub Actions workflow from `main`, specifying that exact Beta tag.
- Official Stable continues at v0.4.1 until an explicitly approved promotion.
