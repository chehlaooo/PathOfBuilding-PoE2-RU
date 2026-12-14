# Source provenance — Russian PoB 0.26.0

Application and English game-data baseline: PathOfBuildingCommunity/PathOfBuilding-PoE2, release v0.26.0, immutable commit `3d6df1a6600976d50131baa5698e606f31e51db5`.

Source: https://github.com/PathOfBuildingCommunity/PathOfBuilding-PoE2/tree/3d6df1a6600976d50131baa5698e606f31e51db5

All 2048 upstream src files were verified against the immutable Git-tree blob hashes before integration. This release uses the complete upstream baseline with documented Russian localization and compatibility modifications. It is not the earlier b9e4 selective-backport candidate.

Russian localization and presentation are inherited from the independently reviewed Russian PoB builds. Official strings originate from extracted Russian game client data using stable IDs and exact English matching. Some missing text has explicitly documented editorial translations in the project evidence. Unmatched new strings may remain English. Translation is a display layer; calculation data remains based on upstream 0.26.0 except explicitly documented compatibility or incomplete-model handling.

The accepted Liberation/DirectWrite renderer is retained. Its established font component SHA256 is `21c15363eb66c733130b42450c5ec8b21396aa60d10f18017a03fa6d2618fdf9`. Renderer source and build provenance are included under Source; upstream renderer DLLs were not silently substituted.

The portable updater targets `chehlaooo/PathOfBuilding-PoE2-RU` and verifies release asset SHA256. Its source is included under Source/Updater. Local/private user builds, account state, API responses and QA drivers are excluded from the distribution.

The package metadata identifies the upstream baseline. It does not certify every game mechanic, every build, or every translated term as tested in game. See the release notes and warnings in the application.
