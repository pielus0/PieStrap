# Code signing policy

**Status: PieStrap is not code-signed yet.** The [SignPath Foundation](https://signpath.org) signs well-known open source projects for free. PieStrap is still too new for that, and we plan to apply again once more people use it. This page describes how signing will work, and will be updated when that changes.

## What gets signed

Only PieStrap's own files, `PieStrap.exe` and `PieStrap-Setup.exe`, built by [GitHub Actions](.github/workflows/release.yml) from a tagged commit in this repository. Files made by others, such as the .NET runtime and PresentMon, keep their own signatures.

## Who decides

| Role | Who |
| --- | --- |
| Committers and reviewers | [pielus0](https://github.com/pielus0) |
| Approver of signing requests | [pielus0](https://github.com/pielus0) |

Changes from anyone else go through a pull request and are reviewed before they are merged. Each release is approved by hand.

## Check a download

Until releases are signed, you can check that a file was built from this repository:

- Compare its SHA-256 with `SHA256SUMS.txt` in the [release](https://github.com/pielus0/PieStrap/releases/latest).
- From version 0.9.8, run `gh attestation verify PieStrap-Setup.exe --repo pielus0/PieStrap` with the [GitHub CLI](https://cli.github.com).

## Privacy

See the [privacy policy](PRIVACY.md).

To report a file that misuses PieStrap's name or signature, follow [SECURITY.md](SECURITY.md).
