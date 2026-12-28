# eSemnBun 0.2.26 — 28 December 2026

[Published release](https://github.com/xfreebird/smartcard/releases/tag/v0.2.26). [PR #43](https://github.com/xfreebird/smartcard/pull/43) merged as `b961f525e40bcc26eec0dee7ed6f54057cc061a2`. It includes [Dependabot #38](https://github.com/xfreebird/smartcard/pull/38), now merged and closed. The tag and signed packages use source `614bd57cdcc7d0f760068ffc1bba629b034926b3`; its tree equals the merge commit's tree.

## Changes and validation

- Fixed optimized Android back-camera OCR initialization: preserve public constructors for manifest-discovered component registrars. The production APK retains `TextRegistrar.<init>()`. Initialization failure returns a usable manual/photo choice.
- Android day-first date input preserves selection and composition. iOS formats compact dates after editing ends. Desktop date inputs do not rewrite text on each digit.
- A successful iOS local authentication opens available saved card copies for the foreground session. Lock/background clears the cache and rejects late results. Exact document/certificate bindings remain. macOS and modern Windows share authentication across saved details within the original deadline. Signing, saved PINs and transfers retain their independent authorization.
- Added missing Change card PIN actions on Android Sign and applicable saved-card screens on Android, macOS, Windows and GNOME. Only the matching selected local reader/card can start a change. RO/EN/RU wording distinguishes the physical card PIN from a saved device copy.
- Migrated the experimental native-token default once for older Apple, Android, GNOME and modern/compatibility Windows settings. Subsequent opt-outs persist; installed vendor clients remain separately authorized.
- Integrated ZXing 3.6.0 with reviewed Maven JAR/POM hashes and strict verification intact. A fresh dependency-cache build compiled both optimized test APKs.

[Final CI 52334091053](https://github.com/xfreebird/smartcard/actions/runs/52334091053) passed every selected job, including native Windows and compatibility Windows, GNOME/Linux packages, Swift core/CLI, macOS integration/mock UI, Android integration/mock UI, and both iPhone/iPad builds and units. CodeQL is green. [Sonar 52334090922](https://github.com/xfreebird/smartcard/actions/runs/52334090922) passes at **81.5% new coverage**, without changing gates or exclusions.

The isolated optimized Release UI driver passed on the connected Xiaomi 22126RN91Y / Android 14 and the emulator: both dates typed in order with correct cursor placement, the back camera opened twice, and bundled OCR read generated TD1 rows. No physical card/PIN operation. The Play app and its saved records were preserved. Files install permission is off and stay-awake is restored.

Focused checks: 58 Android cases; 51 Apple policy cases; 67 macOS and 35 iOS isolated screen-unit cases; Windows policy batches (50 earlier, 34 final affected cases) and the compatibility preference regression. Nine portable C# filesystem-path failures on macOS reproduce at the original main commit; native Windows passes. Full mobile UI journeys remain paused under the existing test policy.

## Distribution

[Release packaging 52334235297](https://github.com/xfreebird/smartcard/actions/runs/52334235297) passed. All **18 public assets** were downloaded and checked against GitHub's digest and the checksum manifest. Native files match the verified staged bytes. Store-only IPA, AAB, PKG and MSIX files are excluded from public downloads.

| Destination | Version/build | Observed state |
| --- | --- | --- |
| GitHub downloads | 0.2.26 | Published; 18 assets |
| iOS App Store | 0.2.26 (226) | VALID, WAITING_FOR_REVIEW; automatic release after approval |
| Mac App Store | 0.2.26 (226) | VALID, WAITING_FOR_REVIEW; automatic release after approval |
| Google Play production | 0.2.26 (1793624711) | Submission activity **28**, In review; full rollout requested |
| Huawei AppGallery | 0.2.26 (1793624711) | Reviewing, API state 5; automatic release after approval |
| Microsoft Store | 1.2.226.0 | Submission 1152921505702867449, PreProcessing |

The owner explicitly approved replacing the macOS and Huawei 0.2.25 reviews. Both replacements were verified and final CI passed before cancellation. The iOS submission is `d82f8ef8-b9b9-481f-a166-1bdd207c6dd6`; macOS is `029f70ef-0ecb-481b-8ec6-164407700138`. Play's Publishing overview and Submission activity show the new production submission in review. No other Play track changed. Microsoft retained the free tier, existing markets and immediate-release mode; its only reported warning is the pre-existing sales-resource warning.

### Windows and package feeds

Modern Windows MSI and standalone CLI have the intended Certum publisher, SHA-256 signatures and RFC3161 timestamps. Independent osslsigncode and native SignTool verify integrity, trust and timestamps; final native verification reports zero warnings/errors. Signing the modern MSI does not add separate signatures to its embedded binaries.

Both **Windows 7 SP1–8.1 x86 and x64** installers are updated to 0.2.26. All 60 compatibility EXE/DLL paths (22 unique byte groups) were signed before linking; the final MSIs were separately signed. Their combined ZIP contains those exact signed installers.

Compatibility binaries retain their original CI provenance from run 52329959389 / synthetic merge `841e7e9159a1c169ba7eb92d09e793d1115ec833`. All compatibility compile inputs are unchanged at the final branch head. Strict staging preserved all 110 original prepared inputs and added only four copies of the authorized vendor runtime identity. The derived 114-input seal and parent chain are retained privately. A supported Windows host verified signatures and linked/checked the MSI databases. Linker ICE91 notices describe the intended per-user directory.

[CLI package workflow 52342007695](https://github.com/xfreebird/smartcard/actions/runs/52342007695) passed, including native Chocolatey installation, CLI help and removal. Repository signatures verify. The release ZIP and Chocolatey package contain the same signed Windows CLI (`72106a2ceb238c74e684c3b8aada0c7e7f6013a2f0a80015c969feaf94ef9cf1`).

### Linux and website

Re-audited all six exact Linux artifacts: dependency headers, x86-64 ELF libraries/symbol floors and Flatpak runtime metadata. Requirements match 0.2.25 apart from version bindings: GLIBC 2.38, GLIBCXX 3.4.30 and GNOME 51 for Flatpak. The CLI archive guidance retains libxml2. Updated all six pinned hashes and EN/RO/RU audited-version labels; retained the guard.

Download catalog, desktop update feeds and CLI package metadata were generated from the published release. All 100 local website tests and the guide organization check pass. [Website 52343698925](https://github.com/xfreebird/smartcard/actions/runs/52343698925) built and deployed successfully. Live EN/RO/RU downloads each return HTTP 200 with the fifteen expected release/package links. All three desktop update feeds report 0.2.26, and live package version plus APT/RPM metadata match the verified signed repositories.

## Limits

Synthetic tests do not establish physical Face ID/Touch ID/Hello acceptance, actual card PIN changes, new Windows 7/8/8.1 runtime acceptance or physical USB-token support. Android retains per-use Keystore authentication for existing individual saved records; opened copies remain cached until lock. No physical-card PIN change was performed.

## Published asset digests

| File | SHA-256 |
| --- | --- |
| SHA256SUMS.txt | `fa3539a977e43e6fd009f53d4315f2df540ecb91131ac8a657b9635479243782` |
| eSemnBun-0.2.26-x64.msi | `1586841260e5d99ff97d0072d4eb01be1c80cf9f718096c3d89948b5b8193397` |
| eSemnBun-0.2.26.apk | `f85d506ea34c1745d7f8e8ffae68ba8a052befc36646a0df68a3f6c3961196a2` |
| eSemnBun-0.2.26.dmg | `d68ac96d89a514a901e6a8e33743eec0620c87398067112bcd05574026296456` |
| eSemnBun-0.2.26.flatpak | `8fa192008a7143e043a48d9cbbcc290ba7b85a56ec8ecbc47c1e0eecb72395c3` |
| eSemnBun-Windows7-0.2.26-x64.msi | `9d3134ec75908fddbc0d695105f8acf644e7be13e100fa1bd7f607674c35c861` |
| eSemnBun-Windows7-0.2.26-x86.msi | `73ac97a042af4dbf0dbe46678ae0c09361b086f92adc5019dd055b9751a5a221` |
| eSemnBun-Windows7-0.2.26.zip | `93a879ff860fdb3897b866d3e84a5ac56ac6244fe588ec15110b3b58f2b1c487` |
| esemnbun-0.2.26-1.x86_64.rpm | `1634f4cd9762b62ad386d578e6fb1a4627c6cd5ea86c1d1694423fcb33646708` |
| esemnbun-0.2.26-linux-x86_64.tar.gz | `c16a8259ee240ea20b679d5031e210dd34d8538b5304bf4659225a516a99f5a6` |
| esemnbun-0.2.26-macos-universal.tar.gz | `7102b2bf2c290afeae1837652759b922918195e288ab9011955ef380d371440c` |
| esemnbun-cli-0.2.26-1.x86_64.rpm | `d36efb4c45074ff570b6a4437b80f6adb865bf845be0683f9ccb04b588490ce0` |
| esemnbun-cli-0.2.26-windows-x64.zip | `59cd957e0d37b0fd209caacbee382a05d53a8409792ffee57216a45425bb22a5` |
| esemnbun-cli.0.2.26.nupkg | `4a4734eb490ddff14d193b3856d26f2ccf7b09ec89702954ff2b1e447847a24d` |
| esemnbun-cli_0.2.26-1_amd64.deb | `7a8882310581cbb37861be272170934c4cfe32e5f144eab711d2b68261f792c5` |
| esemnbun-package-definitions.zip | `97c40fbcf07b862d65e441be650f278c70b88442b32295bd8b0991314ea65db5` |
| esemnbun-package-repositories.tar.gz | `7900d62d3030345b973225c1ac072803b4d360f8297ef6749086ae4364c47367` |
| esemnbun_0.2.26-1_amd64.deb | `fb0cdb86ca6a794f00a805ca3f41e4c0fc9b29b2544ceff9d9b6aba6b17f4dcd` |
