# Switch Drops Lab for Windows 11 x64

This experimental build has its own executable, favorites, settings and WebView2 profile. The original Switch installation is independent.

## Automatic Twitch companion

1. Select **Drops → Sign in on Twitch**. Sign in inside Drops Lab. The login window closes once the Twitch navigation bar indicates a signed-in account. Leave **Play in the background after sign-in** checked and **Use my browser instead** off.
2. Watch a Twitch channel normally. Once playback starts, the muted Twitch player runs behind Switch in the same window. It selects the lowest numeric video resolution offered by the quality menu, preferring the lower frame rate for ties. Startup or ads may temporarily use higher quality. If Twitch does not offer the menu, its default quality can remain active.
3. Open **Drops** to check playback or select **Show Twitch companion** to inspect the player. **Back to Switch** puts it behind the main view again. **Close companion** stops it for the current stream. Uncheck the background option to keep it off across launches.
4. For rewards, choose a channel participating in an [active campaign](https://www.twitch.tv/drops/campaigns). Compare **Check inventory** before and after watching. Twitch determines credit. Background playback and signed-in progress are unverified for your account. See [Twitch's Drops guide](https://help.twitch.tv/s/article/mission-based-drops).
5. If sign-in or progress fails, select **Use my browser instead**. This disables automatic playback. Sign in there and choose **Watch in my browser**. Mute and close that tab manually.

The companion uses extra network and decoding resources. Pausing closes the background player and resuming starts it again. Changing channels replaces it. Stopping, switching away from Twitch or reaching the end of a stream closes it. Switch's main playback filters are unchanged.

**Chat & points** opens Twitch's own chat. The built-in Switch chat remains read-only. The Twitch views share a persistent session under %LOCALAPPDATA%\SwitchDropsLab\TwitchAccount. Sign out through Twitch to end that session. Your normal browser has a separate session.

After building and generating the test streams with ./tests/check.ps1, run ./tests/companion.ps1 -Background to check signed-out detection and simulate a local sign-in event while playing a public Twitch channel. Omit -Background for the manual window test. Both use fresh profiles. Set -Channel to another live Twitch login if needed. Run node tests/player.cjs with Playwright and Edge installed for dialog and playback controls.

## Reading the Drops indicator

The dot beside Drops is gray when the companion is off, amber while it opens or waits for video, and blue when the video's playback position advances. The background player keeps Twitch's own audio enabled and mutes the entire WebView. Revealing it leaves you in control of the sound.

The percentage is separate from playback. A silent, short-lived page in the same Twitch profile checks inventory about every 90 seconds while signed in and playing. Switch compares Twitch's reported watch minutes for the same reward and game. Hover over Drops or open its menu to see the reward, minutes and most recent change.

- **↑33%** means Twitch reported more watch minutes than at the previous successful check.
- **33%** means the first reading or no increase on the latest check. **✓100%** means the watch goal was reached. Claim your reward on Twitch.
- **…** means waiting for a reading, **–** means no matching in-progress watch reward was found and **?** means Switch could not verify progress.

Twitch may delay updates. Inventory is account-wide, so an increase cannot prove which player earned credit. If multiple rewards match, the indicator favors a reward that increased. It never estimates credit from playback time. This depends on the structure of Twitch's inventory data and channel page. External browser tabs cannot be monitored. No inventory data is saved by Switch or sent to another service.

## Main player

Open **Switch/Switch.DropsLab.exe** with its adjacent folders intact. This is a portable .NET 10 Windows Desktop app using Microsoft Edge WebView2 for a local interface. The video is rendered separately by embedded mpv. No developer keys or sign-in are needed.

## Window controls and updates

Drag the Switch logo or empty header space to move the window. Double-click there to maximize or restore. The four icons on the right control fullscreen, minimize, maximize or restore, and close. Press **F** to toggle fullscreen or **Esc** to leave it. Playback controls stay at the bottom.

The circular arrow next to Chat opens **Updates**. Switch checks [GitHub Releases](https://github.com/YoursTrulyZain/Switch/releases) on launch and every six hours. An accent dot appears when an update is available. Choose **Download update**, then **Restart & install** when ready to stop playback. Switch verifies the archive size, GitHub SHA-256 digest, package layout and assembly version. It keeps the app profile separate and restores replaced files if installation fails.

Use **Switch-Windows-x64.zip** for stable builds or **Switch.DropsLab-Windows-x64.zip** for the experimental companion. Extract into separate writable folders. Both require Windows x64, the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) and [WebView2](https://developer.microsoft.com/microsoft-edge/webview2/). Installation does not require a GitHub account.

Pushes to **main** build stable releases tagged **vX.Y.Z**. Pushes to **codex/twitch-drops** build prereleases tagged **lab-vX.Y.Z**. Each updater stays on its own channel. The workflow tests the ZIP before publishing. Run `dotnet run --project tests/updates/Updates.csproj` locally to check version selection, verification and rollback.

## Watch

- Type a Twitch login or paste a Twitch channel, Kick channel, YouTube watch link or YouTube @handle/live URL. Select Watch. Save adds a circle beside search. Click a circle to open it, then click Saved to remove it. Scroll with the wheel, a trackpad or the arrows. The selected channel has an accent ring.
- Switch checks all saved channels at startup and every minute, including those outside the visible row. Green means live, red means offline, and gray means checking or unavailable. Hover for details. Live channels come first, with the most recent saves first within each group. This display order does not change the saved list.
- Twitch profile pictures load as you scroll. Switch caches the image URL locally and uses initials if the picture is unavailable. Standalone Kick and YouTube saves show K and YT. Checks send the saved channel names or IDs to their respective platforms.
- When you open Twitch, Switch looks up YouTube and Kick independently. Saved links take priority, followed by direct social links on the creator's Twitch profile, then same-name accounts. Use **Link sources** to override either match. Prefer a channel link over a YouTube video link that may expire.
- Green means live. Red means offline or missing. A dashed ring around green means a live account has a matching name but may belong to someone else. Click it to review and confirm once. Name-only matches never become automatic backups until you save them. Gray means checking and amber means the lookup failed. Hover for details.
- Switch checks public live status every 90 seconds while watching. This sends the channel identifiers to the platforms even when warm backups are disabled. Public endpoints can change or be rate limited. Switch cannot verify that two broadcasts show identical content. Shortened links and accounts with different handles and no direct profile link may require manual setup.
- The highlighted button is the preferred platform. The bottom bar shows the current source. Only one linked backup runs at once. Click a platform to select it manually. Manual selection and quality changes reopen playback.
- Space or K pauses, M mutes, ↑ and ↓ change volume, C toggles chat, F toggles fullscreen and Ctrl K focuses search. Escape closes the settings panel first, then exits fullscreen. The control bar stays visible in fullscreen. Pin keeps the window above others.
- Chat stays with the linked Twitch channel. Aa changes text size and Time adds timestamps to subsequent messages. The viewer loads global and channel emotes from 7TV, BetterTTV and FrankerFaceZ, plus Twitch emotes in tagged messages. Provider failures leave text. Use the separate Twitch view for account features. This chat lacks badges, pronouns and full ReVive feature parity.

## Audio, appearance and more

- **Audio** adjusts gain from −32 to +32 dB independently of the ordinary volume slider. Start at 0 dB and increase in small steps. Mono mixes both channels. Normalize evens out loudness. Positive gain and normalization use a peak limiter. These settings follow feed switches and reset on exit. Hold Alt + Shift and use ↑ or ↓ for 1 dB steps, U for mute, M for mono and 0 for reset. The filters run in mpv, so the sound can differ from Frame's Web Audio implementation.
- **Settings → Appearance** previews Frame's eight accents, a custom color picker, hex input and true-black AMOLED mode. Save keeps the appearance on this PC. Reset previews Switch's violet theme. The Windows icon stays violet.
- **Settings → More** includes local UTF-8 SRT and VTT files with 0.25-second timing steps, and the 20 most recently played channels. History is stored in this PC's app profile. Removing saved or recent channels and clearing history offer Undo for ten seconds.
- **Settings → More → uBlock Origin Lite** controls the Edge extension in the WebView2 interface, including chat requests. Native mpv video, Streamlink and the channel metadata client send requests outside WebView2. The extension cannot remove server-inserted video ads. If unavailable after upgrading, close all older Switch windows and reopen Switch. The packaged extension is the [Edge build used by Frame](https://github.com/uBlockOrigin/uBOL-home/releases/tag/2026.1214.1444), with its license in src/uBOL.zip. The design and extension loader were adapted from [Frame v1.2.3](https://github.com/YoursTrulyZain/FRAME/releases/tag/v1.2.3).

## Playback behavior

When the primary broadcast ends or reports offline, Switch releases all feeds, cancels source checks, disconnects chat and offers **Try again**. Saved-channel indicators still refresh. For transient failures each feed gets two retries, after 5 and 15 seconds. A minute of stable playback resets the retry budget. A continuous stall must last 30 seconds before a restart, with a longer allowance during marked ad breaks. Pause suspends the stall timer. Windows job objects group the helper processes for cleanup. Chat updates run in batches and keep at most 120 pending messages and 300 displayed rows. Very busy or hidden rooms may skip older messages.

Streamlink 8.6.3 flags Twitch ad date ranges and Amazon-titled segments. Its HLS writer suppresses flagged bytes. Switch listens for pre-roll, filtering and resume messages and monitors playback time and buffering over local mpv IPC. A lower-quality Twitch popout session is kept running muted. If both sessions are affected, Switch tries a linked stream or, without links, another Twitch player type. Once the main session advances stably it returns. The default uses up to three decoders and three streams. Disable backup playback in Link sources to reduce bandwidth. That setting is global.

No guarantees of zero ads or stalls. The backup may receive the same ads. Unmarked ads can pass through, and a clean feed may be unavailable. Sessions use independent playback clocks, so switching can repeat or skip content. A stalled feed can take several seconds to detect. YouTube and Kick have no Switch-specific ad filtering. No external playlist proxy is configured.

## Build and verify

From PowerShell on Windows 11 x64 with the .NET 10 SDK, WebView2 Runtime and Windows tar with 7z support, run `./build.ps1`. It verifies pinned downloads, restores WebView2 and publishes to Switch. Close Switch before rebuilding. The app stores favorites, mappings and volume in its local WebView2 profile under %LOCALAPPDATA%\SwitchDropsLab.

Run `./tests/check.ps1` for playlist classification, a loopback HLS test with marked segments, and a muted handoff test with generated patterns and simulated ad events. This test checks rendered frames saved in cache by mpv. Use `Switch\Switch.DropsLab.exe --live-test CHANNEL` to test a public stream or `Switch\Switch.DropsLab.exe --handoff-test CHANNEL` for a simulated interruption with real feeds. See Switch/test.log. The handoff test injects filter messages and does not prove ad delivery or frame continuity. Test mode logs channel and playback information locally.

After generating clips, run `./tests/playback.ps1` to exercise fullscreen controls and check for surviving players after EOF. Run `./tests/check-audio.ps1` for generated audio measurements and `./tests/shield.ps1` for filtering and extension persistence on isolated WebView2 profiles. The Edge tests in tests/player.cjs and tests/rail.cjs use Playwright. The main app's test modes use cache/SwitchTestProfile and do not write to normal history.

## Source notes

Run `dotnet run --project tests/Discovery.csproj` for discovery parser tests. Add `-- --network` for live lookups. The Twitch profile query uses the public About panel operation also referenced by [RSSHub](https://github.com/DIYgod/RSSHub/blob/master/lib/routes/twitch/live.ts).

- [Original PurpleTV mirror](https://github.com/NyanArchive/PurpleTV/tree/4f99372ae3e140f46c6fbb6b2ee6a5b31bd725e6/app/monolith/src/main/java/tv/purple/monolith/features/proxy) includes a proxy selector, playlist hooks and network interceptors. Its toolchain also patches Android ad classes. This does not identify the configuration on a particular phone.
- [ReVive AdVolume](https://github.com/alienware377/PurpleTV-ReVive/blob/c5cd16880239e8aa10660562e1ad58bd7ff3d9b9/xposed/app/src/main/java/tv/purple/xp/AdVolume.kt) lowers ad audio. [Twitch Patched](https://github.com/ryykitty/twitch-patched/tree/96813381fae1149b867aa7e94e64b1fcb561fcc6/extensions/twitch/src/main/java/dev/twitchpatches/extension/ads) contains alternate player sources and backup warmup. No Android code was copied.
- Playback tools are separate upstream binaries from [Streamlink Windows](https://github.com/streamlink/windows-builds/releases/tag/8.6.3-1), [mpv Windows](https://github.com/shinchiro/mpv-winbuild-cmake/releases/tag/20261210) and [yt-dlp](https://github.com/yt-dlp/yt-dlp/releases/tag/2026.12.12). See [Streamlink Twitch plugin](https://github.com/streamlink/streamlink/blob/8.6.3/src/streamlink/plugins/twitch.py) for ad detection. These binaries have their own licenses.
