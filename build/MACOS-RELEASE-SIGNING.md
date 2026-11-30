# macOS release signing

## Set up a release Mac

1. Install Xcode. Select it under **Xcode → Settings → Locations → Command Line Tools**. Run `xcode-select -p` and `xcrun notarytool --version` from Terminal to verify the selection.
2. In **Xcode → Settings → Accounts → your Developer Program team → Manage Certificates**, check for **Developer ID Application** and **Developer ID Installer**. The application identity signs the app and disk image. The installer identity signs the PKG. The login Keychain needs the matching private key for each certificate. When moving from another Mac, export both identities as password-protected `.p12` files and import them on the new Mac. If the original keys are unavailable, the team Account Holder can create replacements. [Apple’s Developer ID certificate guide](https://developer.apple.com/help/account/certificates/create-developer-id-certificates/) · [Apple’s signing identity guide](https://developer.apple.com/documentation/xcode/sharing-your-teams-signing-certificates)
3. Choose a notarization profile name. If you can read Apple submission history with an existing profile, use it. To create a profile, run the command below and enter an Apple app-specific password at the prompt. [Apple’s notarization workflow](https://developer.apple.com/documentation/security/customizing-the-notarization-workflow/)

   ```zsh
   xcrun notarytool store-credentials "mac-release" \
     --apple-id "YOUR_APPLE_ID" --team-id "YOUR_TEAM_ID"
   ```

For a future migration, keep encrypted copies of the two signing identities in secure storage and record the team ID and profile name.

## Verify and build in Terminal

Run these commands from the repository root in your logged-in macOS session. Use your stored profile name. For PublisherStudio, change the product name in the preflight command to `PublisherStudio`.

```zsh
security find-identity -v
export MACOS_NOTARY_KEYCHAIN_PROFILE="mac-release"
xcrun notarytool history --keychain-profile "$MACOS_NOTARY_KEYCHAIN_PROFILE"
pwsh -NoProfile -File ./build/Initialize-MacReleaseTrust.ps1 -ProductName LocalGPT -SelectedRuntimes osx-arm64
pwsh -NoProfile -File ./Build-Release.ps1
```

For a Mac with several teams’ identities, set `MACOS_DEVELOPER_ID_APPLICATION` and `MACOS_DEVELOPER_ID_INSTALLER` to the exact names shown by `security find-identity -v`. Select both identities for the notarization profile’s team.

If Keychain prompts during a release you started, check which signing tool is requesting access to which identity. Enter the password for that Keychain. The password for the login Keychain is usually your Mac login password. Choose **Allow** for one request, or **Always Allow** to grant future access to that signing tool. [Apple’s Keychain access guide](https://support.apple.com/en-us/guide/keychain-access/kyca1243/mac)

## Follow notarization

LocalGPT packages the requested runtimes before notarizing the macOS installers one at a time. It waits for the final status of each known Apple submission, staples accepted artifacts, and saves Apple’s diagnostics on rejection. Use `notarytool history` from another Terminal to check progress.

If an upload ends without a submission ID, retain the signed artifact and its `.notary-state.json` together. Rerun from the same source and output directory to reconcile its transaction with Apple history. Changing the release source fingerprint or passing `-ForceRebuildArtifacts` can replace the saved files.

For test packages without Apple notarization, pass `-AllowUnsignedMacPackages`. These packages are intended for local testing.
