# Building includeAPI

This guide covers the `0.2.7.1` stable version.

includeAPI is one of the two Windows x64 installers, alongside the standard
edition. Runtime behavior
and source settings are described in `INCLUDEAPI-USER-GUIDE.md`; prepare the
pinned native toolchain as described in `DEVELOPMENT.md`. End users do not
install global build tools.

## Inputs and preparation

- `native-toolchain.json` pins the workspace .NET SDK/runtime, WebView2 SDK,
  projection assemblies, Microsoft bootstrapper and Inno compiler.
- `backend/toolchain.json` pins the official Node executable/source, upstream
  archive, manifests, locks, patches and dependency-source metadata.
- `backend/dependency-sources.json` maps every production package to its exact
  npm archive and preferred editable source archive, with hashes and caveats.
- The original upstream AGPL root license and conflicting ISC package metadata
  are both retained. The local adapter and covered modifications are offered
  under AGPL-3.0-only; the separate original .NET/UI remains MIT.
- Exact patch 0001 uses Node's built-in Brotli decoder. Patch 0002 removes unused
  database dependency declarations from dan-any's package metadata, not its JS.
  The unused esbuild/server and database dependency graph is not installed.
  The upstream worker source is otherwise preserved. In 0.2, the adapter sets
  `RATE_LIMIT_MAX_REQUESTS=0` before importing the worker, disabling its local
  request-count limiter without an additional upstream patch. Provider limits,
  response-size, timeout and concurrency bounds still apply.

Run from the checkout on Windows x64 with build-time Node/npm and tar available:

```text
node scripts/prepare-includeapi.mjs
node --test backend/tests/*.test.mjs
node backend/tests/real-worker-health.mjs
```

An optional offline full-source bundle can still be prepared with
`node backend/prepare-corresponding-source.mjs` and inspected for license
review, but it is not embedded in the installer or uploaded as a release asset.
The public source download for each release is the GitHub tag archive; the
exact upstream commit and dependency source URLs are recorded in
`../backend/CORRESPONDING-SOURCE.md`.

Runtime preparation uses locked npm production packages without lifecycle
scripts or shell wrappers, applies exact hash-checked patches and emits
`.deps/includeapi/payload-inventory.json`. It does not install a Windows service
or change firewall rules. The offline real-worker health test makes no provider
requests. For library rebuilding/replacement, follow
`../backend/CORRESPONDING-SOURCE.md`; custom builds must be labeled as such and
cannot pass official-release gates.

Run the native regression harness, UI check and browser tests from the project,
plus `node --test tests/*.test.mjs`. Audit both UI and production backend
packages. A zero-advisory audit is not a proof of security. Real-player/provider
acceptance is separate from fixture tests and must use isolated user data;
never read or publish saved external API credentials, private paths or viewing
history.

## Final artifacts

Commit reviewed sources before the final build. Replace VERSION below with the
`<Version>` value in `desktop/NativeCommon.props`; do not copy a version from an older Release:

```text
node scripts/build-release.mjs --version VERSION --installer-only
node scripts/build-release.mjs --version VERSION --installer-only --include-api
node scripts/test-release.mjs --version VERSION --installer-payload STANDARD_PAYLOAD --evidence artifacts/includeapi-validation/final-standard
node scripts/test-release.mjs --version VERSION --include-api --installer-payload INCLUDEAPI_PAYLOAD --evidence artifacts/includeapi-validation/final-includeapi
```

Use the payload paths reported by the corresponding build commands and a new
evidence directory for each test run. Keep BaoMiHua closed for offline
artifact/lifecycle QA, then explicitly conduct actual movie acceptance on the
same final payload. Each installer has a manifest-hashed payload. Ordinary
builds retain a 210 MiB budget; includeAPI
has a separate 350 MiB budget and exact API inventory. Runtime PowerShell,
batch wrappers, private credentials and private WebView2 remain prohibited.
The includeAPI 16,384-file ceiling does not apply to ordinary manifests.

The includeAPI installer no longer embeds a corresponding-source ZIP. Its
`api/THIRD-PARTY-NOTICES.md` points to the GitHub tag archive for the same
version, and the repository records the exact upstream commit, dependency
source URLs, patches and build controls in `backend/CORRESPONDING-SOURCE.md`
and `backend/dependency-sources.json`. No source archive is uploaded as a
Release asset, so the installer returns to roughly 106 MB. This avoids
duplicating a large already-compressed archive inside the installer.

Additional actual source-picker/lifecycle QA is available in
`scripts/test-includeapi-runtime.mjs`, with a new isolated profile and the player
closed. Do not overwrite or uninstall an existing user's application for QA.
Local debugging may use `--allow-dirty`; a custom dependency is explicitly
marked custom/dirty and cannot be published as an official release.

## Publication

These build commands do not push, merge, tag or publish. Publication requires
separate user authorization after final-byte, real-source and license checks.
Use a draft Release, verify uploaded assets by downloaded bytes, then publish
with the concise version title and only the user-visible update points in the
release body. Mark `-beta.N` versions as prereleases and `0.2.7.1` as stable.
Publish the two EXE installers. Put installation, upgrade, source-link,
known-issue and SHA-256 details in `CHANGELOG.md` and `SHA256SUMS.txt`, not in
the public release body. Do not rewrite old assets or tags except for an
explicitly authorized same-version reissue.

The withdrawn 0.2.3 had a one-time authorized same-version republication. It
does not change the normal no-rewrite rule. Old digests and withdrawal evidence
remain local; an equal version does not trigger an update notification.
