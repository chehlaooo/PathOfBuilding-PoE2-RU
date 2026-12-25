# Russian PoB 0.28.0 RU beta 6
Based on https://github.com/PathOfBuildingCommunity/PathOfBuilding-PoE2/tree/e149e23ace8f0af29a50b385d0703c28b3b74701 with RU changes from unpublished beta 5, jewel localization and editorial updates to the tree. Historical notes follow.

# Russian PoB 0.27.0 RU beta 5
Includes seven upstream changes after v0.27.0 through https://github.com/PathOfBuildingCommunity/PathOfBuilding-PoE2/commit/e4c49200f27521d0cae3dc64c299f3cbd78efde8 and Russian trade, flask and configuration text. The Russian base is documented below.

## Russian PoB 0.27.0 RU beta 4
Based on [v0.27.0](https://github.com/PathOfBuildingCommunity/PathOfBuilding-PoE2/tree/fe64d19f40608af7595d4a737441c7651aa33e2f), with Russian interface, compatibility, localization and renderer changes derived from 0.26.0 RU beta 3. English game data includes upstream 1.0 changes. Russian game strings include inherited build 27464856 and earlier client extracts, supplemented by editorial translations. Some English text and unsupported calculations remain.

The Liberation/DirectWrite renderer, clipboard support, legacy gem handling and file-delta updater are carried forward. The new update dialog reads release notes as plain text. Optional support opens Boosty only on user action. See LICENSE.md and LICENSE-i18n.md.

## Historical provenance of the previous Russian base

# Source provenance — Russian PoB 0.26.0

Application and English game-data baseline: PathOfBuildingCommunity/PathOfBuilding-PoE2, release v0.26.0, immutable commit `3d6df1a6600976d50131baa5698e606f31e51db5`.

Source: https://github.com/PathOfBuildingCommunity/PathOfBuilding-PoE2/tree/3d6df1a6600976d50131baa5698e606f31e51db5

All 2048 upstream src files were verified against the immutable Git-tree blob hashes before integration. This release uses the complete upstream baseline with documented Russian localization and compatibility modifications. It is not the earlier b9e4 selective-backport candidate.

Russian localization and presentation are inherited from the independently reviewed Russian PoB builds. Official strings originate from extracted Russian game client data using stable IDs and exact English matching. Some missing text has explicitly documented editorial translations in the project evidence. Unmatched new strings may remain English. Translation is a display layer; calculation data remains based on upstream 0.26.0 except explicitly documented compatibility or incomplete-model handling.

The accepted Liberation/DirectWrite renderer is retained. Its established font component SHA256 is `21c15363eb66c733130b42450c5ec8b21396aa60d10f18017a03fa6d2618fdf9`. Renderer source and build provenance are included under Source; upstream renderer DLLs were not silently substituted.

The portable updater targets `chehlaooo/PathOfBuilding-PoE2-RU` and verifies release asset SHA256. Its source is included under Source/Updater. Local/private user builds, account state, API responses and QA drivers are excluded from the distribution.

The package metadata identifies the upstream baseline. It does not certify every game mechanic, every build, or every translated term as tested in game. See the release notes and warnings in the application.


## Дополнение RU beta 2 — 15.12.2026

База оригинала остаётся официальной0.26.0 / 3d6df1a6600976d50131baa5698e606f31e51db5. Выборочно перенесены незавершённые upstream PR; это не новая официальная версия.

- PR2833 tree DAT:415f14ab69fd272e6c3e6b60c4e41edd27a3241e.
- PR2822 skills/flags (включает2821):60e901cb28c6a5564132b08989b52151f10c73a2.
- PR2825 ascendancies/minions:aa46f37f290badea4105356fd5087cf678dcd5c0.
- PR2821 f55ec132c2ecf66fa5b1ad3fbc58d55c32c72ab9 сохранён как источник зависимости, отдельно не применялся.

Собственные адаптации: union RU предупреждений/legacy; exact skill/stat устранение перекрытий локальных карт;960recipe/13keys;19records selection metadata без изменения новых stats;24RUимени и31строка, часть editorial;305existingDefences options. Источники game DAT и коэффициенты PR не выдаются за независимо проверенный игровой тест.

Ограничения:133derivedEN/6714processed;24finiteoptionstatEN;361optioncaptionfallback. Way of Stonefist не поддержан. Полная миграция config наград кампании не перенесена. Не сертифицированы все уровни/режимы/приспешники. Bone Shrapnel explosion остаётся явно исключён из DPS из-за неподтверждённого коэффициента; предупреждение сохранено.


## RU file-delta updater

Schema1 SHA-pinned external Update manifest, exact base/target inventory, changed-file ZIP, transactional staging/backup/rollback and successful native Main-frame nonce handshake. Legacy three-argument full archive mode retained; source in Source/Updater/PoB2RUUpdater.cs and DeltaUpdate.cs. Updater protocol is a RU implementation, not an upstream calculation change.


Recipe tooltip fix: tree1_0 node.infoRecipe explicitly prefers numeric-UV spriteMap rather than raw filename-bearing assets; full960recipes/2880icons checked and native51509 tooltip rendered. No raw stats or numerical changes.


RU beta 3 | 2026-12-17 | Steam 27464856 selected DAT/CSD | editorial RU descriptions and poison | upstream d08a7d88 Soul Eater, e342f247 Enfeeble only.
