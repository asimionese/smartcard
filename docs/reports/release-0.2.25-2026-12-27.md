# eSemnBun 0.2.25 — 27 December 2026

[Public release](https://github.com/xfreebird/smartcard/releases/tag/v0.2.25), built from `404137cc97031861f06265c16809bfc3da7be0ba` on main. The owner requested all-platform publication and replacement of pending reviews, confirmed real-card Change PIN acceptance, and connected SimplySign before signing.

## Builds and downloads

[Release 52162990876](https://github.com/xfreebird/smartcard/actions/runs/52162990876) passed every packaging job and held publication for local Windows signing. [Mac App Store upload 52162994023](https://github.com/xfreebird/smartcard/actions/runs/52162994023) passed separately. Apple and modern Windows use build 225; both Android editions use 1793624710.

The macOS DMG passed stapling, Developer ID signature and Gatekeeper verification. Its universal CLI passed signature/notarization verification for arm64 and x86_64. Both Android APKs passed upload-certificate, package, version and edition checks; the AAB signature verified.

Copies of the workflow's Windows MSI and standalone CLI were signed with the connected Certum publisher and RFC3161 timestamps. Independent osslsigncode checks accepted integrity, certificate chains and timestamps. This signs the MSI container and the standalone CLI; it does not separately sign every executable embedded in the MSI. No fresh Windows installer runtime test was performed for this version.

| Signed file | SHA-256 |
| --- | --- |
| eSemnBun-0.2.25-x64.msi | `f8b363b7fd38b8e126029a726673e98338be3e1a3e0e0ead7406cdb67ae4afe6` |
| esemnbun.exe | `8eb63b5cf2070f0d0a5cf305415350a69e9cd063f9e4c38a8430a4cf4396c77c` |
| esemnbun-cli-0.2.25-windows-x64.zip | `593ec4ee56804817c65a89e08593b76c3d99a1bf9caf6c8bd7056a2620039538` |

All eleven public installers/archives and the original checksum file were downloaded after publication and matched the verified staged bytes. [CLI package repositories 52165251669](https://github.com/xfreebird/smartcard/actions/runs/52165251669) passed APT installation, RPM signatures and Chocolatey install/uninstall checks. The Chocolatey package contains the exact signed CLI above. Both package-feed signatures verified against the pinned signing key. The final release has fifteen files and a checksum entry for every other asset. Store inputs and the AppGallery APK remain private Actions artifacts.

Windows 7–8.1 retains the verified 0.2.24 compatibility installers, whose source did not change. Their existing release files remain available. The website catalog preserves these links alongside the new modern-platform downloads.

## Store submissions

These are submission states, not approval or public availability.

| Store | Confirmed result |
| --- | --- |
| Apple iOS | 0.2.25 (225), VALID, WAITING_FOR_REVIEW; automatic release after approval. Submission `82c493fb-a4c9-448d-9db4-174a30277c80`. |
| Apple macOS | Withdrew 0.2.21 only after replacement build 225 became VALID; reused the editable version/listing as 0.2.25 and submitted build 225. WAITING_FOR_REVIEW; automatic release after approval. Submission `e73e81cd-fe9b-4477-9d3c-7df558e685e2`. |
| Google Play | [Publisher 52164558335](https://github.com/xfreebird/smartcard/actions/runs/52164558335) submitted production at 100% with code 1793624710 and verified the committed bundle/track. Console shows 0.2.25 under Changes in review, with automated quick checks running. Other tracks were preserved. |
| Microsoft Store | Submitted package 1.2.225.0; Partner Center confirms PreProcessing with Immediate publication. Previous 1.2.224.0 remains published. |
| Huawei AppGallery | Canceled the old 0.2.21 review in the Console, attached the verified AppGallery edition 0.2.25 (1793624710), updated and verified EN/RO/RU release notes, and submitted. API state 5 and Console 0.2.25 Reviewing confirmed. Existing descriptions, privacy tags and reviewer certificate-data disclosures were preserved. |

The replacement AppGallery APK SHA-256 is `6d2089e95f6d7c003be8fb0be7b6ae5a6d852d6c9d3487617e63ce6bb37c910b`. The Play AAB SHA-256 is `3f31238dcf8425643f3c7818a6d8e8a515b76ddecaa75c506f86d79bd9223279`.

## Validation and website

Generated store metadata matches its catalog, and the release diff passed whitespace validation. Packaging, the publishing workflows and [Sonar](https://github.com/xfreebird/smartcard/actions/runs/52162991725) passed. [Platform CI](https://github.com/xfreebird/smartcard/actions/runs/52162991698) was still running its native UI checks at publication; its completed Swift core, Windows, Linux and Android jobs passed. Mobile mock UI journeys remain paused under the existing project setting. No new physical token, NFC or Bluetooth acceptance is claimed.

Download metadata and all three desktop update manifests advance to 0.2.25. The package catalog advances to 0.2.25. [Website deployment 52167987785](https://github.com/xfreebird/smartcard/actions/runs/52167987785) succeeded. The live English, Romanian and Russian downloads pages each returned HTTP 200 and exactly fifteen expected GitHub release links. All three desktop update feeds report 0.2.25. The live package version and APT/RPM metadata match the verified signed repositories. Catalog follow-up CI 52167987825 passed.

The first website deployment correctly stopped at the Linux requirements guard. Re-audited the six exact public 0.2.25 Linux files: DEB/RPM architecture and dependency headers, every included ELF executable's dynamic dependencies and symbol versions, and the Flatpak bundle metadata. All native executables are x86-64 and require at most GLIBC_2.38 / GLIBCXX_3.4.30 / CXXABI_1.3.11. The desktop DEB still requires GTK 4.14+ and libadwaita 1.5+ with the t64 libraries; the RPM/CLI requirements retain their existing floors. Flatpak identifies org.gnome.Platform/x86_64/51. Updated the guard to all six new SHA-256 values and the localized requirements to 0.2.25; explicitly included the already linked libxml2 in the CLI archive requirements. These are artifact requirements, not new distribution runtime acceptance.

The refreshed website passes all 100 local Node tests with zero skips. Guide regeneration updates only the six localized Linux overview/setup pages; its drift check passes. The Linux guard retains exact per-artifact SHA-256 and architecture assertions.

Release CI 52162991698 subsequently completed successfully across all selected jobs, including both iOS device-family builds and unit tests. CodeQL and Sonar also passed. The final website change is limited to release metadata, audited requirements/pins, generated guide copy and release documentation.

Each iOS device-family job reported 493 core tests passed, nine opt-in core tests skipped, and 201 app tests passed, with no failures.
