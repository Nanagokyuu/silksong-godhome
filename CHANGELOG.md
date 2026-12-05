# Changelog

Newest first. Release archives and full notes: https://github.com/passionsugar/silksong-godhome/releases

## 0.12.8 (2026-12-05)

Hornet is no longer dimmed in the Hall of Gods, contributed by Nanagokyuu (PR #6). Saves need no changes; pantheon records carry over.

- **Hornet looks normal in the Hall of Gods** (Hollow Knight Godhome). The hall is lit only by its spotlights, and its ambient light is black. Silksong's shader darkens Hornet by the ambient light, so in the hall she looked much darker: a grey mask and a dull cloak. In dark Hollow Knight rooms like this one, Hornet now ignores the ambient light. The statues and the room keep their dark look, and Hornet goes back to normal as soon as you leave.

手办屋里大黄蜂不再偏暗，由 Nanagokyuu 贡献（PR #6）。存档不用动，万神殿纪录照常保留。

- **手办屋里的大黄蜂恢复正常亮度**（前作神居）。手办屋只靠聚光灯照亮，环境光是纯黑。丝之歌的着色器会按环境光压暗大黄蜂，所以她在手办屋里明显偏暗：面具发灰，披风发暗。现在在这种很暗的前作房间里，大黄蜂不受环境光影响；石像和房间照旧是暗调，一离开就恢复原样。

## 0.12.7 (2026-12-05)

Fixes for statue fights and the Hall of Gods. Saves need no changes; pantheon records carry over.

- **No white screen after First Sinner.** When First Sinner falls, her body flashes the screen white and fades it back a moment later. If the trip back to the Hall of Gods (Hollow Knight Godhome) finished loading during that moment, the white stayed and covered the whole screen. Arriving in the hall now clears it. The white-then-black fade after the Widow is handled the same way.
- **Maggots no longer follow you back.** Returning to the lobby after a fight now clears maggots picked up in the fight. Walking between lobby rooms doesn't clear them, and within a pantheon they still carry over to the next fight, as in the game.
- **The silk spool matches your silk.** After returning from a fight, the spool could keep showing the silk from the fight even though your silk was full again, or keep the length from a Silk binding. The spool is now redrawn from your actual silk and capacity when you arrive in the lobby, when each fight starts (single fights and pantheons), and at the rest stops.
- **The 7 copied statues in the Hall of Gods show their prompt.** Walking up to them showed an empty frame instead of "Challenge". They now show the same prompt as the other statues and open the challenge panel.

雕像战和手办屋的修复。存档不用动，万神殿纪录照常保留。

- **原初罪者打完不再白屏。** 原初罪者倒下时尸体会把整屏闪白，一下子再淡回去。回手办屋（前作神居）的加载正好在这一下里完成时，白幕就留下来盖住整屏。现在到了手办屋会把它掀开。黑寡妇倒下后的淡白再淡黑也一样处理。
- **蛆水不再带回来。** 打完回到大厅，战斗里沾上的蛆水会清掉。在大厅房间之间走门不清；万神殿里照游戏的规矩带到下一场。
- **丝轴和丝对得上了。** 打完回来，丝已经回满，丝轴却可能还停在战斗里的值，或者还是灵丝束缚压过的长度。现在到达大厅、每一场开打（单场和万神殿）、休息点，都按实际的丝和上限重画丝轴。
- **手办屋复制的 7 尊雕像有提示了。** 以前走近只出一个空的提示框，没有“挑战”。现在和其他雕像一样出提示，能打开挑战面板。

## 0.12.6 (2026-12-05)

Godhome battle music, and a fix for Lace's missing music. Saves need no changes; pantheon records carry over.

- **Godhome battle music.** Like Hollow Knight's Godhome, where Oro & Mato, Paintmaster Sheo and the Great Nailsage Sly fight to the Gods & Glory theme instead of a track of their own, four bosses who become opponents without a battle theme of their own now fight to a Godhome battle track in this mod: Pinstress, Shakra, Garmond & Zaza, and Lost Garmond. This applies only to fights started from the mod's Godhome save, never to your normal saves.
- **A setting for it.** The game's Sound settings have a new row under Hero Voice: "Godhome Battle Music: Godhome / Original". It looks and works like the rows above it, and Reset to Defaults sets it back to Godhome. Changing it from the pause menu during a fight switches the track right away. The value is kept in the mod's BepInEx config (`Audio.GodhomeBossMusic`).
- **Lace's first fight has its music again.** Lace starts fighting as soon as you arrive, before the room's own music has started. The room's music then arrived late and replaced her battle theme, leaving the fight silent. A room's music that arrives after a boss has started its battle theme is now ignored, and only during Godhome fights.

神居战斗音乐，修好蕾丝第一战没有音乐。存档不用动，万神殿纪录照常保留。

- **神居战斗音乐。** 前作神居里，奥罗与马托、画师希欧、大师斯莱打的是“神与荣耀”，不是自己的战斗曲。本作也有几位从 NPC 变成对手、没有自己战斗曲的，在神居里改放神居战斗曲：针姬、沙克拉、加蒙德与扎扎、失心加蒙德。只在神居存档开的战斗里换，普通存档不受影响。
- **可以选。** 游戏的“声音”设置里，“主角声音”下面多了一行“神居战斗音乐：神居 / 原版”，样式和操作跟上面几行一样，“重置为默认值”会恢复成神居。战斗中在暂停菜单里改，正在放的马上换过去。设置存在模组的 BepInEx 配置里（`Audio.GodhomeBossMusic`）。
- **蕾丝第一战有音乐了。** 蕾丝一进场就开打，比场景自己的背景乐还早；背景乐晚到，把她的战斗曲顶掉了，整场没有音乐。现在 Boss 已经放了战斗曲之后才到的场景背景乐不再放（只在神居的战斗里）。

## 0.12.5 (2026-12-05)

A fix for statue difficulty tiers. Saves need no changes; pantheon records carry over.

- **Double Weave and Severed Thread now apply to every hit.** Some boss attacks deal damage straight from the boss's script instead of through a normal hit. Examples are Lost Lace's grab-and-slash and cross slash, and Phantom's thrust when the parry misses; frost, bites and damage over time work the same way. These used to ignore the tier and always deal their base damage. They now follow the same rule as other hits: Double Weave doubles them and Severed Thread kills in one hit. This applies to statue fights in both the Hall of Gods and the Loom sanctum.
- If every hit still takes only one mask on Double Weave or Severed Thread, check for another mod that caps damage. One example is NoMore2Damage ("Invulnerable Clamp"), which turns every hit into 1 damage and overrides the tiers.

雕像难度档的修复。存档不用动，万神殿纪录照常保留。

- **重织、断丝对所有伤害都生效。** 有些 Boss 招式不走普通的受伤流程，而是由 Boss 的脚本直接扣血，例如失落的蕾丝抓住你连砍、十字斩，魅影没格挡住的刺穿；冰冻、啃咬和持续伤害也一样。这些伤害以前不看难度档，总是扣原来的量。现在和其他伤害同一个规则：重织翻倍，断丝挨一下就死。手办屋和织忆圣所的雕像挑战都一样。
- 如果选了重织、断丝，每下仍然只扣一格血，请检查有没有装压低伤害的模组。比如 NoMore2Damage（“Invulnerable Clamp”）会把每次伤害都改成 1，难度档就被它盖掉了。

## 0.12.4 (2026-12-04)

Bindings for the Hall of Gods, hot springs and lifeblood, and tougher bosses, contributed by TwilightLZH (PR #4). Saves need no changes; pantheon records carry over.

- **Bindings in the Hall of Gods** (Hollow Knight Godhome). A binding stand now stands just inside the Hall of Gods, between the record plaque and the first statue. It opens the same four-binding panel as the pantheon doors. The bindings you pick apply to every statue fight during this visit, stay set when you return from a fight, and are cleared when you leave the hall or quit the save. The Loom sanctum (used without Hollow Knight) has no stand.
- **The hot springs heal** (Hollow Knight Godhome). Soaking in one of the three springs (atrium, roof and the pantheon rest stop) restores a mask every second and silk at the Sylphsong pace. Each dip also refills your red tools, but not liquid ones, so the springs can't be used to stack lifeblood; liquids refill at benches.
- **The hot-spring rest stop keeps your health.** Arriving there no longer heals you: you keep the health, lifeblood and silk from the last fight, and soak or sit down to recover. Sitting on the bench still heals fully, clears lifeblood, and refills tools and liquids. The bench rest stop (used without Hollow Knight, or when the spring can't load) heals you on arrival as before.
- **Lifeblood for bindings.** Each binding used on a completed pantheon now counts once per door (20 in all). At 8 or more, pantheon rest stops have a lifeblood cocoon; strike it to release 3 lifeblood bugs (4 at 12 bindings, 5 at 16). With Hollow Knight installed, the lifeblood door in the atrium shows the same count and opens to the Blue Room at 8.
- **Tougher bosses.** About 20 bosses have more health in Godhome fights.
- The binding descriptions now say "for this challenge", since bindings also apply to statue fights.

手办屋束缚、温泉和蓝血，Boss 更耐打，由 TwilightLZH 贡献（PR #4）。存档不用动，万神殿纪录照常保留。

- **手办屋可以套束缚**（前作神居）。手办屋进门处、记录牌和第一尊雕像之间多了一个束缚台，打开的是和万神殿门前一样的四锁束缚面板。选好的束缚对这次进屋的所有雕像挑战生效，打完回屋还在，离开手办屋或退出存档时清空。没装前作时用的织忆圣所没有束缚台。
- **泡温泉回血回丝**（前作神居）。前厅、屋顶和万神殿休息点三处温泉，泡在水里每秒回一格血，灵丝照风灵谣的节奏回。每次下水还补一次红工具，药液类不补（免得在温泉里反复喝、泡、叠蓝血），药液在长椅上补。
- **温泉休息点保留血量。** 到温泉休息点时不再直接回满：上一战剩下的血、蓝血和丝都带着，泡温泉或坐长椅再回。坐长椅照旧回满血、清蓝血、补工具和药液。备用的长椅休息点（没装前作，或温泉加载不了时用）到场就回满，和以前一样。
- **束缚换蓝血。** 通关的万神殿里用过的束缚，每扇门每种计一次（共 20）。满 8 个时，万神殿休息点会有一个蓝血茧，打开飞出 3 只蓝虫（12 个 4 只，16 个 5 只）。装了前作时，前厅的蓝血门显示同样的计数，满 8 个打开，通往蓝血房。
- **Boss 更耐打。** 约 20 个 Boss 在神居里的血量调高。
- 束缚说明从“这次万神殿连战”改成“这次挑战”，因为手办屋的雕像挑战也能套束缚。

## 0.12.3 (2026-12-04)

macOS support, contributed by Nanagokyuu (PR #3). Gameplay is unchanged; saves and pantheon records carry over.

- **The archive now includes `install.sh` for macOS.** Open Terminal in the extracted folder and run `bash install.sh`: it installs BepInExPack and the dependencies from Thunderstore (plus UnitySceneRepacker when Hollow Knight is installed), then copies the mod. `bash install.sh --uninstall` removes it, and `--game-dir "<game folder>"` points it at a game installed elsewhere. On Apple Silicon, launch through Rosetta 2 (see the README). Tested on macOS by the contributor. The Windows install is unchanged.
- Hollow Knight is also found in the macOS and Linux Steam libraries and as `hollow_knight.app`. `Hk1GameDir` in the config may now be wrapped in quotes or point at `hollow_knight_Data` itself.
- On macOS the Loom menus use PingFang, Hiragino Sans GB or STHeiti for Chinese text.

支持 macOS，由 Nanagokyuu 贡献（PR #3）。玩法没有改动；存档不用动，万神殿纪录照常保留。

- **压缩包里多了 macOS 用的 `install.sh`。** 在终端进入解压后的文件夹运行 `bash install.sh`：它会从 Thunderstore 装 BepInExPack 和前置插件（有前作时还装 UnitySceneRepacker），再复制模组。卸载用 `bash install.sh --uninstall`，游戏装在别处加 `--game-dir "游戏文件夹"`。Apple Silicon 要用 Rosetta 2 启动（见 README）。macOS 由贡献者实测。Windows 的安装方式没变。
- 找前作时也会查 macOS、Linux 的 Steam 库和 `hollow_knight.app`。配置里的 `Hk1GameDir` 可以带引号，也可以直接填到 `hollow_knight_Data`。
- macOS 上织忆界面的中文用苹方、冬青黑体或华文黑体显示。

## 0.12.2 (2026-12-03)

- **The benches in the Hollow Knight Godhome lobby now restore silk and tools**, like the hot-spring bench at the pantheon rest stops. Sitting down refills your tools at once, and silk comes back one segment at a time at the Sylphsong pace, with its glow and sound. Before, these benches only restored health. Sitting, saving and getting up work as before. The Loom sanctum bench (used without Hollow Knight) already did this and is unchanged.

- **前作神居大厅的长椅现在也会回灵丝、补工具**，和万神殿休息点的温泉长椅一样：坐下后工具马上补满，灵丝照风灵谣的节奏一格一格回满，有光效和音效。以前这几张长椅只回血。坐下、存档、起身和以前一样。没装前作时用的织忆圣所长椅本来就会补，没有变。

## 0.12.1 (2026-12-01)

- **Mask binding caps masks at 5** (0.12.0 set it to 4). Nothing else changed: Bind still heals 3 masks under the silk binding.

- **面具束缚改为最多 5 格**（0.12.0 是 4 格）。其余不变：套着灵丝束缚时缚丝照样回 3 格。

## 0.12.0 (2026-12-01)

Bindings back to their earlier values. Saves need no changes; pantheon records carry over.

- **Silk binding no longer reduces healing.** Bind heals 3 masks again (Multibinder 2 + 2), and Beast and Witch crest heal caps are back to normal. Silk binding only caps the spool at 9 silk, as before 0.10.8.
- **Mask binding caps masks at 4 again** (it was 5 since 0.10.7).
- The silk binding description on the pantheon doors no longer mentions healing.

束缚改回原来的数值。存档不用动，万神殿纪录照常保留。

- **灵丝束缚不再减少回血。** 缚丝又回 3 格（多重缚丝器 2 + 2），兽类、巫类纹章的命中回血上限也恢复原样。灵丝束缚只把丝轴压到 9 格，和 0.10.8 以前一样。
- **面具束缚改回最多 4 格**（0.10.7 起是 5 格）。
- 万神殿门上灵丝束缚的说明去掉了回血的内容。

## 0.11.0 (2026-12-01)

Fix for PCs without Hollow Knight. Saves need no changes.

- **The title screen no longer gets stuck when Hollow Knight is not installed.** Without Hollow Knight the installer skips UnitySceneRepacker, and with 0.10.9 and earlier the title then showed only the logo and the menu never came up. A debug-only part of the mod referenced UnitySceneRepacker types in a way that made the game's own startup scan of all types fail without that plugin. PCs with Hollow Knight installed were not affected.
- If "模式选择" shows only Classic and Steel Soul, with no Loom of Recollection, the mod did not load. A fresh install with the 0.10.4–0.10.8 one-click installer left DataManager missing (fixed in 0.10.9): run this version's install.bat again.
- Packaging now checks the built plugin for such references, and if any plugin type fails to load, the log names it.

没装前作的电脑上的修复。存档不用动。

- **没装前作《空洞骑士》时，标题画面不会再卡住。** 没有前作时安装脚本不装 UnitySceneRepacker。0.10.9 及以前，这时标题画面只有标志，菜单一直出不来：模组里一段调试用的代码引用了 UnitySceneRepacker 的类型，缺了这个插件，游戏启动时扫描全部类型就会出错。装了前作的电脑不受影响。
- 新建存档的“模式选择”里只有“经典”和“钢铁之魂”、没有“织忆圣所”，说明模组没加载上。用 0.10.4–0.10.8 的一键安装在全新电脑上装的，DataManager 没装上（0.10.9 已修）：用这一版的 install.bat 再装一遍。
- 打包时会检查插件里有没有这类引用；插件里万一有类型加载不了，日志会写明是哪个。

## 0.10.9 (2026-11-30)

One-click installer fix, plus small fixes from the 0.10.8 review. Saves need no changes.

- **The one-click installer works on a fresh install again.** Since 0.10.4 it stopped with "DataManager was not installed" on a PC that never had DataManager: that package keeps its DLL at the top level next to a `plugins/languages` folder, and only the folder was copied. If you got around it by placing the DLL by hand, nothing to do.
- **Pantheon times no longer include a stalled load.** When the game freezes for a while during a load (for example after switching windows), that time is no longer added to the pantheon time and best record, and a fight time can no longer come out negative.
- **A stall while a boss's extra scene loads no longer sends you back to the lobby** with an arena error. The other waits (results screen, HUD, hub bench) ignore such stalls too.
- **The arena entry input fallback only steps in when Hornet never gets control after entering.** It no longer cuts short a hit recoil, a Bind or a hard landing in the first seconds of a fight.
- **Hall of Gods (Hollow Knight Godhome):** if you leave the workshop before every statue is carved on the first visit, carving resumes on the next visit, so second-form statues get their own art instead of keeping the first form's.
- The four binding descriptions use the same wording. The installer and readme call the new-game menu "模式选择", as the game does.
- Small robustness fixes: the roof lever and platform, statue pedestals, the rest bench, and boss intro input locks are released before a rest stop.

一键安装修复，以及 0.10.8 审查里的几处小修。存档不用动。

- **一键安装在全新电脑上又能装完了。** 0.10.4 起，没装过 DataManager 的电脑会停在“DataManager 没装上”：这个包的 dll 放在最外层，旁边还有一个 `plugins/languages` 文件夹，以前只复制了那个文件夹。手动放过 dll 绕过去的，不用再动。
- **万神殿用时不再算进加载时卡住的时间。** 加载时游戏卡了一阵（例如切了窗口），这段不再加进万神殿用时和最佳纪录；单场用时也不会再是负数。
- **Boss 的附加场景加载时卡一下，不再报场地出错回大厅。** 结算、HUD、大厅长椅的等待也一样不算这种卡顿。
- **进场后的操作兜底只在大黄蜂进场后一直拿不到操作时才出手**，不再打断开战头几秒里的受击后坐、缚丝和重落地。
- **前作神居手办屋**：第一次进屋没等石像雕完就离开的，下次进屋接着雕，第二形态的雕像会换成自己的石像，不再一直用一形态的。
- 四种束缚的说明统一了写法。安装脚本和说明里的“选择模式”改成游戏里实际显示的“模式选择”。
- 几处健壮性小修：屋顶拉杆和平台、雕像台座、休息点长椅；去休息点前还掉 Boss 开场演出的输入锁。

## 0.10.8 (2026-11-30)

Pantheon routes, boss health and bindings reworked; arena, rest stop and Hall of Gods fixes. Based on a community contribution (PR #2 by TwilightLZH). Saves need no changes; earlier pantheon records carry over to the new routes.

Pantheons:

- **New routes.** Pantheons I–IV now have 12 / 12 / 11 / 10 fights with one rest stop each; Pantheon V has 45 fights and seven rest stops (after fights 6, 12, 18, 24, 30, 35 and 40). Cogwork Clapper joins Pantheons II and V. Pantheon V uses the harder variant where a boss has two (Moss Mother duo, Skull Tyrant invasion, Savage Beastfly rematch).
- **Health adjusted for 14 fights** (statue fights too), with phase thresholds moved to match: Moss Mother 120 → 520, Bell Beast 150 → 540, Lace 250 → 600, Fourth Chorus 500 → 400, Widow 360 → 720, Phantom 650 → 520, Forebrothers 720 / 520 → 648 / 468, Crawfather 1300 → 1100, Garmond and Zaza 460 → 700, Cogwork Clapper 190 → 270 each, Palestag 480 → 600, Crust King Khann 1650 → 1500, Summoned Saviour 500 → 840, Moss Mother duo 350 → 280 each.
- **Needle binding caps the needle's upgrade level at 2** for the run instead of capping damage at 13, so everything that scales with the needle follows.
- **Silk binding also heals one mask less per Bind** (Bind 3 → 2, Multibinder 2 + 2 → 1 + 2, Beast and Witch crest heal caps one lower).
- **Tool uses carry over between fights** and are refilled at rest stops, like health and silk.
- **Rest stops:** health and tools are restored on arrival. Silk is kept from the last fight and comes back while you sit on the bench (Sylphsong). Rest benches never become the respawn point.
- **Grand Mother Silk and Skarrsinger Karmelita start on their own** once you land; the challenge prompt is gone.
- **Phantom ends when its health reaches zero,** without the final parry sequence.
- **Input is held during long boss intros** (First Sinner, Grand Mother Silk, Lost Lace), so Hornet cannot wander into the intro.
- **Arena fixes:** Fourth Chorus and the Savage Beastfly rematch keep you inside the fight area; Fourth Chorus's lava platforms no longer stay in the Beastfly rematch; Garmond and Zaza and Bell Eater start reliably; The Unravelled's hatch is closed on every entry; entry points moved for Lost Garmond, Pinstress, Bell Eater and Lost Lace.
- **Hornet no longer stays frozen after entering an arena** while still moving from the previous fight (dashing or diving out).
- **A pantheon run is no longer dropped as "scene change never finished"** when the game clock jumps after a stall (for example after switching windows during a load). The Godhome transition effect is no longer cut short by the same jump.

Hall of Gods and hub (Hollow Knight Godhome):

- **Loading a save puts you straight into the hub,** on the hub bench you last sat on.
- **The roof shortcut works:** striking the roof lever drops the vine platform, and it stays down.
- **Statues are laid out evenly** in two rows, each standing on its pedestal. Statues appear one by one as they are carved instead of behind a black screen, and are cached on disk, so later visits are instant.
- **Single-form statues no longer show the red dream particles,** and no statue is hidden behind a foreground pillar.
- **Returning from a statue fight** hands the statue back for inspection as soon as you have control.
- **The Godhome save card** in the save list shows the Loom of Recollection name and background.
- **The log no longer reports `Failed to call function SaveGame`** each time you return to a pantheon door.

万神殿路线、Boss 血量和束缚调整；场地、休息点、手办屋修复。基于社区贡献（PR #2，TwilightLZH）。存档不用动，以前的万神殿纪录沿用到新路线。

万神殿：

- **新路线**：前四个万神殿改为 12 / 12 / 11 / 10 场，各有一个休息点；第五万神殿 45 场、七个休息点（第 6、12、18、24、30、35、40 场之后）。机枢击钹者加入第二、第五万神殿。有两个版本的 Boss，第五万神殿用更难的那个（双苔母、颅骨暴君入侵、远野再临的兽蝇）。
- **14 场 Boss 调整血量**（雕像战也生效），阶段线一起调：苔藓之母 120 → 520，钟道兽 150 → 540，蕾丝 250 → 600，第四圣咏团 500 → 400，黑寡妇 360 → 720，幽影 650 → 520，监工兄弟 720 / 520 → 648 / 468，鸦虫教父 1300 → 1100，加蒙德 & 扎扎 460 → 700，机枢击钹者每只 190 → 270，苍白苜鹿 480 → 600，壳王卡汗 1650 → 1500，蒙召救主 500 → 840，双苔母每只 350 → 280。
- **织针束缚改为连战期间织针最高 2 级**，不再是伤害封顶 13：跟着织针等级算的都一起降。
- **灵丝束缚另外每次缚丝少回一格血**（普通缚丝 3 → 2，多重缚丝器 2 + 2 → 1 + 2，兽类、巫类纹章缚丝回血的上限各少一格）。
- **工具的剩余次数跨场携带**，到休息点才补，和血、丝一样。
- **休息点**：到场回血、补工具；丝带着上一场剩下的，坐上长椅后由风灵谣慢慢回。休息点的长椅不会变成复活点。
- **崇高圣母灵丝、斯卡尔歌后卡梅莉塔落地后自动开打**，不用再按“挑战”。
- **幽影血量归零就判胜**，不再打最后那段弹反。
- **较长的 Boss 开场演出期间锁住输入**（原初罪者、崇高圣母灵丝、失心蕾丝），人不会在演出里乱跑。
- **场地修复**：第四圣咏团、远野再临的兽蝇把人留在战斗范围里；兽蝇的场地里不再留着第四圣咏团的熔岩平台；加蒙德 & 扎扎、噬钟者稳定开战；失缚怨魂的门盖每次进场都是关着的；失心加蒙德、针姬、噬钟者、失心蕾丝的入场点调整。
- **进场后不再有一段动不了**：上一场是冲刺、下砸着离场时会这样。
- **不再误判“场景切换一直没完成”而作废连战**：游戏卡顿以后时钟一下子跳一大截（例如加载时切了窗口）会这样。前作的连战转场特效也不再因此被提前撤掉。

手办屋和大厅（前作神居）：

- **读档直接进大厅**，落在上次坐过的大厅长椅上。
- **屋顶的捷径能用了**：敲屋顶的拉杆，藤蔓平台掉下来，以后一直放着。
- **雕像等距排成两排**，都站在台座上。进手办屋不再黑屏等雕刻，石像一尊一尊出现；雕好的存在磁盘上，以后再进马上就有。
- **单形态的雕像不再带梦境版的红色粒子**，也没有雕像被前景的石柱挡住。
- **从雕像的战斗回来**，一拿回操作雕像就能再次交互。
- **存档列表里神居存档的卡片**显示织忆圣所的名字和背景。
- **每次回到万神殿门前，日志里不再报 `Failed to call function SaveGame`**。

## 0.10.7 (2026-11-27)

Fixes and changes from player testing, update recommended. Saves need no changes.

Hall of Gods (Hollow Knight Godhome):

- **Every boss has its own statue.** Seven pairs of unrelated bosses shared a statue, so its lever switched one boss into another. They are split up: the hall now has 43 statues, seven of them copies of Hollow Knight statues placed in empty spots. A lever only switches between forms of the same boss.
- **Levers on every boss with more than one form,** and none on single-form bosses.
- **Single-form statues show one plaque** instead of two.
- **The red glow beside the pedestal** is lit only for the second and later forms, and fades in and out when you switch, as in Hollow Knight.
- **Statue sizes follow the bosses' real sizes** on one common scale. Very tall or wide ones are capped to fit the hall.
- **Statues stay on their pedestals** while the lever lowers and raises them, and no longer jump back before the next form rises.
- **No input after falling out of the map.** If Hornet takes no input for 2 seconds while nothing (cutscene, menu, bench) has taken control, control is restored, the same as pausing and resuming.

Pantheons:

- **Silk skills are no longer blocked by the tool binding,** like spells under Hollow Knight's charm binding.
- **The spool binding redraws the silk spool** at its bound length, so the remaining capacity is visible.
- **Mask binding raised from 4 to 5 masks.** Many Silksong attacks deal two.
- **The binding icons on the pantheon doors** are Silksong's needle, mask, tool and spool icons instead of Hollow Knight's.

修复和调整版本，建议更新，存档不用动。

手办屋（前作神居）：

- **每个 Boss 有自己的雕像**：以前有 7 对不相干的 Boss 共用一尊雕像，推杆会把一个 Boss 换成另一个。现在全部拆开，手办屋共 43 尊，其中 7 尊照前作的雕像复制，放在空位上。推杆只切换同一个 Boss 的不同形态。
- **有多个形态的 Boss 都有推杆**，只有一个形态的没有。
- **单形态的雕像只摆一块牌子**，不再是两块。
- **底座旁的红色光晕**只在第二及以后的形态亮，切换时淡入淡出，和前作一样。
- **雕像按 Boss 的真实大小**、统一比例；特别高或特别宽的压到放得下。
- **推杆升降时雕像不再偏离底座**，下次切换也不会先瞬移回原位。
- **掉出地图后动不了**：没有演出、菜单、长椅等占用控制，却 2 秒不接输入时，自动恢复操作（和暂停再继续一样）。

万神殿：

- **工具束缚不再挡丝技**，和前作护符束缚不挡法术一样。
- **灵丝束缚时丝轴按受限后的长度重画**，看得清实际容量。
- **面具束缚从 4 格改为 5 格**：丝之歌里一次扣两格的攻击很多。
- **万神殿门上的束缚图标**换成丝之歌的织针、面具、工具、丝轴。

## 0.10.6 (2026-11-27)

Fixes from player reports, update recommended. Saves need no changes.

- **Frozen at the start of each pantheon's first fight.** The Hollow Knight challenge door tells Hornet to enter the next room without input, and Hollow Knight hands control back in a cutscene that Godhome skips. You now have control as soon as you land.
- **Cross Stitch equipped by itself after Phantom.** Phantom's defeat grants the parry and equips Cross Stitch; in a pantheon that loadout carried into every later fight. Loadout changes the game makes during a fight are no longer carried over. Changes you make at a rest bench still are.
- **Clover Dancers ended after the first phase.** The win now waits for the second phase.
- **Savage Beastfly (Far Fields rematch) hovering at the side without attacking.** The entry point is inside its wake range, which cut its opening setup short. It now finishes the setup and chases you.
- **Roof of the Hollow Knight Godhome.** Once the first four pantheons are done, strike the lever above the fifth door to open the leaves, as in Hollow Knight. The exits to and from the roof were on a physics layer that Silksong's Hornet never touches, so jumping in did nothing. They work now.

修复版本，建议更新，存档不用动。

- **每个万神殿第一场开始时动不了**：前作的挑战门让大黄蜂“不接输入地进下一个房间”，前作靠一段演出交还操作，神居跳过了那段演出。现在落地就能操作。
- **打完幽影自动装上十字缝**：幽影倒下时游戏给了弹反、自动装上十字缝，万神殿里这套配装一直带到后面各场。现在战斗中游戏自己改的配装不带到下一场；休息点长椅上自己换的照旧带。
- **三叶草舞者第一阶段打完就判胜**：现在要等第二阶段打完。
- **残暴的兽蝇（远野再临）飞到一边停着不打**：入场点在它的开战范围里，开场设置没做完就开打了。现在设置做完、会追着人打。
- **前作神居的屋顶**：前四个万神殿完成后，照前作用骨钉敲第五扇门上方的拉杆，打开叶子。去屋顶和从屋顶回来的出口原来在丝之歌的大黄蜂碰不到的物理层上，跳进去没反应，现在能用了。

## 0.10.5 (2026-11-27)

Bug fixes, update recommended. Saves need no changes.

- **Floating after Grand Mother Silk.** After the win you could stop falling: jumping kept rising, only the glide brought you down. The original ending sequence makes Hornet's body kinematic and hides her, and Godhome left the arena before that was undone. Godhome now ends the fight at her Death Hit, before the ending sequence (her own stop-attack and clear actions still run). Leaving any fight puts Hornet's body, gravity and visibility back. In the lobby, a body left kinematic is fixed as soon as you have control.
- **Rosaries and shell shards no longer run out in the Godhome save.** Rosaries stay at 9999 and shell shards at the game's cap. Spending is waived, so refilling the Rosary Cannon and the Architect crest's crafting can be used freely. Normal saves are not affected, and the tool binding in pantheons works as before.
- **Moss Mother (Weavenest Pair) entry.** The entry point was outside the arena wall and could leave you stuck outside the map. You now arrive on the arena floor. Hazard respawns and retries after a death land on the same spot.

修复版本，建议更新，存档不用动。

- **打完崇高圣母灵丝后浮空**：落不下来，按跳一直往上升，只有滑翔能往下落。原版结局演出会把大黄蜂的刚体设成运动学并隐藏她，神居在还原之前就离开了战场。现在在她的 Death Hit 判胜，不再进入结局演出（她自己的停攻击、清弹幕照常执行）。离开任何一场战斗时都把大黄蜂的刚体、重力和显示改回来；大厅里刚体还是运动学的，一能操作就修好。
- **神居存档里念珠、工具碎片用不完**：念珠保持 9999，碎片保持游戏上限。花费全部免除，念珠炮补弹药、建筑师纹章的现场打造可以随便用。普通存档不受影响，万神殿的工具束缚照旧生效。
- **苔藓之母（织巢双生）入场点**：以前在场地墙外，可能被卡在地图外面。现在直接落在场内地面；危险复活和死亡后重试也落在同一个位置。

## 0.10.4 (2026-11-26)

One-click installer (`install.bat`); fixes from a code audit of 0.10.3: pantheon crest and tool changes at rest benches now last the whole run, blue masks carry over between fights, on-screen notices for errors, the Hollow Knight Godhome victory transition can no longer hang, timer display, Pinstress entry steps.

一键安装（`install.bat`）；按 0.10.3 的代码审计修复：万神殿休息点换的纹章、工具带到连战结束，蓝色面具照实带到下一场，出错时屏幕提示，前作神居胜利转场不再卡住，计时显示，针姬进场步骤。

## 0.10.3 (2026-11-26)

Fixes from player reports: Pinstress invisible, Shakra and Garmond slipping into dialogue mid-fight, First Sinner HUD, Savage Beastfly losing aggro, entry points moved off nine bosses, crest slots, bench and item popups.

玩家反馈修复：针姬隐身、沙克拉和加蒙德打到一半变回对话、原初罪者没有血量显示、残暴的兽蝇丢失仇恨、挪开 9 场的入场点、纹章槽、长椅和获得提示。

## 0.10.2 (2026-11-26)

HUD missing in Godhome saves and after Widow; audio in the Hollow Knight Godhome rooms; Fourth Chorus platforms.

神居存档和打完寡妇后 HUD 不显示；前作神居房间的声音；第四圣咏团的浮台。

## 0.10.1 (2026-11-26)

New Godhome saves go to the Hollow Knight Godhome again; Pantheon of Pharloom name; save-guard and return-to-title fixes.

主菜单新建的神居存档重新直接进前作神居；纺络万神殿改名；存档保护和回标题的修复。
