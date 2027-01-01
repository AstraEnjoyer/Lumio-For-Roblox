# Using Machy and privacy

## Setup and updates

[**Download the latest Windows x64 release**](https://github.com/AstraEnjoyer/Machy-Roblox/releases/latest). Choose the Machy ZIP ending in **win-x64.zip**. Right-click the ZIP, choose **Extract All**, and open **Machy.exe**. The unsigned build includes the .NET runtime.

Machy opens centered in the primary display’s work area. It uses up to 1445 × 874 logical pixels and at most 90% of each available dimension.

On Windows, **Close** or **Alt+F4** sends Machy to the system tray by default. Click its tray icon or open Machy again to restore the same window. To quit, right-click the icon and choose **Exit Machy**. Turn off **Settings → Appearance → Close to system tray** to quit on close. The separate tray shortcuts setting controls whether the icon stays visible while the window is open.

On first launch, Machi asks for a nickname, an optional picture and three to five games you like. Choose a PNG, JPEG or WebP up to 8 MB and 16 megapixels. These choices stay on this device and are excluded from settings backups. Your game picks help shape **For you** when personalization is on. **Skip setup** discards your draft. Once the sidebar tour starts, **Skip tour** saves your choices and takes you Home.

Existing installations go straight to Home. Choose **About Machy → Replay welcome tour** to try setup or change your choices.

To update Machy, use **About Machy → Latest release**. Quit the old app completely and extract the new version into a fresh folder. Machy uses the existing `%LOCALAPPDATA%\Lumio` directory. If only the older Astral folder exists, Machy moves it to that location or uses it in place if locked. Profiles, widget layouts, playtime, backups and recovery files carry over. The default Astral and Lumio window titles become Machy. Other custom titles stay as saved. Update any pinned shortcuts to point to **Machy.exe**. The update check in Settings is for Roblox Player.

1. If Player is missing, choose **Install Roblox**. Machy downloads the official installer over HTTPS, checks its Windows signature and Roblox Corporation publisher, then starts setup. If setup fails, **Settings → Get Roblox** opens Roblox’s download page.
2. Pick Balanced, Performance or Quality. **Profiles → New profile** copies the currently selected settings. The profile picker beside **Play** or **Launch Roblox** saves the selected profile immediately. Reopen the picker to see the checkmark, or choose **Manage profiles** to edit it. Changes in **Graphics** save to the selected profile immediately.
3. Close any running Player and choose **Launch Roblox**. On a featured game, open the profile picker to find this action. Machy applies your profile before starting the desktop app. Sign in through Roblox. Machy never needs account credentials or cookies.
4. **Settings → Check for updates** compares the installed folder with the public Windows release. Different channels may report a different build. **Run installer** invokes the official setup flow.

Machy looks for the newest Player executable under `%LOCALAPPDATA%\Roblox\Versions\version-*`. Microsoft Store installs and custom installation paths are outside this detection scope. On other operating systems, you can edit profiles and open Roblox in a browser. Website mode does not apply graphics overrides or run the native client.

## Customize, Quick Play and Advanced

**Customize** brings together a cursor and Shift Lock designer, custom sound and font files, and the Shift Lock preference. **Quick Play** finds games by name, place ID or URL. Pin your favourites, save a Windows shortcut, browse available servers or reopen a game.

In **Cursor studio**, click either colour square to mix red, green and blue, or enter a six-digit hex colour. **Use one colour** copies the start colour to the end. Turn on **Match theme colour** to preview your accent on both the cursor and Shift Lock. Mono uses its light or dark foreground. Turn the switch off to return to your manual colours.

Click **Save cursor set** to enable the new set. Sets saved with theme matching follow the current accent each time you launch through Machy with mods enabled. Earlier sets keep their own settings. If Roblox is running, close it first. Exported ZIPs contain the images from when you saved the set.

**Advanced** slides a second menu over the main sidebar. The Roblox website and Server status links sit below Activity. Open Bootstrapper, Deployment, Mods, FastFlags, Global settings, Integrations or Activity. Use the back arrow or Esc to return. To change the FPS limit, open **Advanced → Global settings**, check **FPS limit**, drag the slider or use the arrow keys to set a value, then choose **Apply now** with Roblox closed.

**Statistics** is on the main sidebar. Turn on **Track playtime** to count time while Roblox Player and Machy are both open. Current session updates every second while Statistics is visible. Hover a calendar square or bar for exact times. Click a day or use the arrows to review earlier weeks. Daily totals use local dates and remain on this device. Earlier versions recorded only a lifetime total, so those hours stay in Total recorded. Reset playtime clears the total, daily records and per-game times after confirmation.

**Advanced → Mods** loads community previews from the Froststrap CDN as they come into view. You can still browse and download packs when previews are unavailable.

See the [feature guide and Froststrap comparison](froststrap-coverage.md) for supported formats, recovery, privacy, and which features require Windows or unavailable APIs.

![Machy’s Quick Play page](quick-play.png)

## Profile

Select **Profile** just above Settings. The separate **Profiles** page manages launch settings. Click Machi to choose a PNG, JPEG or WebP picture up to 8 MB and 16 megapixels, with a maximum of 8,192 pixels per side. Machy saves a square crop locally. Right-click it to remove it. Your bio can be up to 240 characters and saves when you leave the field. Pictures, bio and playtime stay on the device and are excluded from settings exports.

Select a game to view its details. **Recent games** shows the five newest games from your local history. **Most played** ranks up to five games by recorded time. To start recording, turn on **Statistics → Track playtime** and **Advanced → Integrations → Read recent places from local Roblox logs**. Disabling recent games hides both lists and stops recording per-game time.

Per-game times are estimates. Machy checks the current Player log for joins and disconnects while both apps are open. When it can identify a game, it saves the game ID, name and time. Menus, missed log markers and multiple running Players can affect the estimate. Earlier total hours stay in Statistics.

## Home and search

Home fills the window with a game cover when artwork is available. The slideshow alternates between **Recently played** and the discovery feed, skipping repeated games. Use the left and right arrows, swipe horizontally on a trackpad or use Shift + mouse wheel to change games. The arrows fade after launch and return when you move the pointer nearby. The bottom-right dots show your position. Click the progress pill to pause or resume the eight-second rotation. **Play** joins through the installed Windows Player with your selected profile. The info button opens the game page and servers.

Scroll down or select **Browse games** to reveal both grids. Cards ease in from left to right as each row enters view. The slideshow fades into your chosen background. Rest the pointer on a game for 50 ms to preview its cover. The waveform, eye and person icons show how many people are playing now, total visits and players per server. A dash means the count is unavailable. Scroll up or use the up arrow to fade back into the slideshow. With **Reduce motion** enabled, use the arrows to change slides manually. While the first cover loads, Machi holds its place. **Open Roblox**, profile selection and **Browse games** stay available. If no artwork loads, choose **Try again**.

- **Search games** on Home or press **Ctrl+F**. Local matches appear immediately. Enter two or more characters to search Roblox by name, or paste a place ID or public game link. **More results** fetches another page when available. **Esc** or the clear button restores the current feed.
- In **Ctrl+K**, choose **Games** to search Roblox, or use **Ctrl+G** from any page. The shortcut always focuses game search. Select **Games** again to return to Machy search. Under **Settings → Appearance → Spotlight game search**, choose Ctrl+G, Ctrl+Shift+G, Alt+G or Ctrl+J. Ordinary Spotlight queries stay local. Home and Spotlight have independent queries. Live game searches send the search text to Roblox after a short typing pause.
- The feed starts with a page of up to 12 games. Machy preloads more results near the bottom and decodes thumbnails roughly one screen ahead. Opening a game or another tab keeps visible Home covers and your scroll position. Use the floating up arrow to animate back to the top. Scroll again to interrupt the animation. Machy rotates through public Roblox searches and follows page tokens, skipping duplicate games. It keeps up to 96 cards on screen and in scrollback. The feed pauses if the network fails or no new games are available. Use **Show more games** to retry.
- **For you** ranks games on your device. Machy combines your setup picks, recent games and interests with vote quality, player counts compared with the previous seven days, your private ratings and recent game updates. Games need at least 100 votes and 70% likes. With play tracking enabled, Machy skips games with six or more hours played. Each group of ten allows up to two picks per genre or creator and aims for two outside your usual interests.
- Select **−** on a recommendation to mark it **Not interested**. On a game page, use **Your rating** to rate a game or remove your rating. Ratings stay on this PC. They are separate from public Roblox votes.
- Turn off personalization under **Advanced → Integrations** for **Discover**. With personalization on, Machy remembers recommendations you saw and games you launched locally. With time tracking and recent games enabled, it also records session length. Leaving within two minutes counts against a game. Playing for at least ten minutes or returning another day counts in its favour. These signals lose half their weight every two weeks. **Advanced → Activity → Clear history** clears discovery events, hidden games and saved genre history. It preserves ratings, setup picks, play totals and Roblox logs.
- Home skips a [small list of root place IDs](../src/Machy.Core/GameFilter.cs), brainrot keywords and short imperative titles like “Grow a Garden”. This heuristic can miss games or hide unrelated ones. It leaves your recent games and pinned shortcuts intact. Search responses must reach the device for classification. Home discards flagged candidates before adding them to the feed or fetching their details and images.
- When a search matches those rules, choose **Blur slop** (default), **Filter slop** or **Show slop**. The choice carries across Home search, Spotlight’s Games mode and Quick Play, and survives restarts. Opening a blurred result shows its full details. The preference only affects search.
- While Home is visible, Machy refreshes recent games and up to 16 visible feed cards about every six seconds. Background refreshes update details in place and reuse unchanged images. They pause during search, on other pages and while minimized, and slow down after network failures.
- The app requests current game names, player counts and thumbnails from Roblox’s public games and thumbnail APIs. Requests use public search topics, an ephemeral session ID, page tokens and game universe IDs. Machy does not send its saved genre history or Player logs. The app verifies root place IDs for catalog entries. Machy caches public chart and search results with game details and votes. When requests fail, it uses saved results if available and backs off after rate limits. With no saved games, Home offers a retry. Use the refresh icon beside the feed search box to update both Recently played and the feed immediately. Local name matches remain available in search.
- On Windows, **Recently played** uses the latest 12 Player logs. If more than two rows are available, hover the stack for a peek or click **View all** to search recent games locally. **Ctrl+F** focuses the search field and **Esc** clears it or returns to Home. Machy checks up to 16 distinct place IDs, newest first. After Roblox resolves their universe IDs, multiple places in the same game share one entry. Replaying the game moves it to the front and retains the latest place as the join destination. Both grids keep decoded thumbnails for 60 seconds after they leave the loading area. Returning within that minute resets the timer. Removing a game from the feed or clearing its history can release it sooner. The slideshow keeps its current cover and preloads neighbouring covers near the top of Home. Returning to a card can download its image again. Machy reads the last 512 KiB per log under `%LOCALAPPDATA%\Roblox\logs`. Machy sends place IDs to Roblox to resolve the experience, name and thumbnail. The log files stay on your PC. Unavailable places retain their ID. Disable this lookup in **Advanced → Integrations**. Logs may be incomplete and may cover multiple Roblox accounts on the same Windows user profile.
- Use **Ctrl+K** to find **Recently played** or **Friends on Roblox**. The latter opens Roblox’s own connections page. Sign in on Roblox to see private activity. Machy has no authenticated access to your social graph.
- Press **Ctrl+K** or the search icon to find pages, profiles, settings, commands or games, including games not yet scrolled into view. Use **↑** and **↓** to select, **Enter** to open and **Esc** to dismiss.
- The Discord and GitHub icons in the title bar open the Machy community invite and repository. Machy still checks for Roblox Player about every three seconds. Use **Settings → Roblox Player → Refresh** to check immediately. Drag a blank area to move the window or double-click to maximize and restore.

![Searching for games in Spotlight](search.png)

## Experience pages

Open a card from Home, recent games or Spotlight, or select the name in Quick Play. The details panel shows the creator, description, playing count, visits, favourites, server size and dates when available. For games with multiple images, move near either edge of the gallery to reveal the arrows. You can also swipe horizontally or use Shift + mouse wheel over the image. The dots show your position among up to five images. The current cover also fills the window as a softly blurred backdrop until you leave the game page. **Pin** saves a Quick Play shortcut. **Back** or **Esc** restores your previous position.

Choose a profile beside **Play** (below it in narrow windows). Home and game details share the selection. Close any running Roblox Player before pressing **Play** to apply new graphics settings on launch.

**Servers** opens two rows of cards in game details and Quick Play. **Show All** enables smooth scrolling (instant with Reduce motion) and loads up to 50 servers at a time. Scroll near the end for another batch. **Show less** returns to the preview. Choose **Most players**, **Least players** or **Best ping**. Ping compares the values Roblox reports across loaded servers. Your own latency can differ. Clear **Exclude full servers** to see full servers with joining disabled.

Machy requests up to five portraits per server using public player tokens or IDs provided by Roblox. Tokens stay in memory. When player data is unavailable, cards show open spots and capacity.

**Play** and public server **Join** on this page use the detected RobloxPlayerBeta.exe directly, even when Windows has no app assigned to roblox: links. Machy applies enabled settings first when Player is closed. It keeps the original place ID for subplaces. Roblox controls authentication, access, updates, server availability and joining. The separate Quick Play shortcut buttons follow the direct link preference in Integrations.

## Statistics

Open **Statistics** to review your current session, daily playtime and activity calendar.

![Machy Statistics with sample playtime data](statistics.png)

## Widgets

Open **Widgets** in the sidebar. Drag a preview into place or select the blue **+** to move it from the center to a free side of the window. With Reduce motion on, placement is immediate. For an active widget, use the red **−** to remove it or the arrow to reposition it. Adding and removing widgets uses a short scale and blur effect that follows your motion settings. Unlock its position before moving it.

Select **Music Player** below its preview to adjust the same controls as **Settings → Music Player**. If nothing is playing, Machy remembers the placement for the next Windows media session.

The gallery adapts to one or two columns. It uses a local copy of your Windows wallpaper when available, with built-in artwork as a fallback. Select a widget to preview your changes. Hover over a setting to highlight its connection to the preview. Move the pointer across a card or scroll to see the layered backgrounds move. Reduce motion disables this effect. Catalog values are examples. Select a widget's name to choose large or compact size, lock it, or turn it off. You can also right-click a placed widget to remove it.

- **Performance** reads Windows CPU and memory usage once a second while the widget is visible. Large adds a rolling history of up to 48 samples.
- **Keystrokes** lights up W, A, S, D and Space while held. Large adds left Shift. Machy text boxes are excluded.
- **Mouse Motion** shows pointer movement. Its trail fades back to the center. Reduce motion hides the trail.

- **Clock** uses local time. Choose 12-hour or 24-hour time. Large adds the date.
- **Battery** reads Windows power status every 30 seconds. Large adds an estimate when Windows provides one. Desktops without a battery show **No battery**.
- **Weather** requires a city. Select **Weather**, enter a city and choose **Set**. While the widget is active, Machy sends the saved city to [Open-Meteo geocoding](https://open-meteo.com/en/docs/geocoding-api) and uses the first match’s coordinates for current conditions. Clear the field and choose **Set** to stop requests. Choose Celsius or Fahrenheit. Updates are about 20 minutes apart. Weather data by [Open-Meteo](https://open-meteo.com/) and location data by [GeoNames](https://www.geonames.org/) under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/).

For all meters, **Widget scale** adjusts size from 75% to 150% independently of the **Large size** layout. **Solid background** and **Accent border** improve contrast. Music Player has its own size and cover tint controls.

### Desktop HUD editor

Choose **Widgets → Edit desktop HUD** or right-click a desktop grip and choose **Edit desktop HUD**. You can also open the editor from the tray. Hold **Shift** while dragging a gallery preview or a meter grip to start editing with that widget selected. Ordinary dragging still works.

- Select **Add HUD** or **Search** to place a widget or select one already on the desktop. The editor uses previews. Selecting Music Player for desktop placement moves it out of the dock only when you save.
- Drag to move, or use the arrow keys for small adjustments. **Shift** makes arrow steps larger. Hold **Alt** while dragging to bypass snapping. **Preferences** controls the grid, snapping and spacing guides. The grid also appears during ordinary dragging when enabled.
- The same **HUD preferences** open beside **Edit desktop HUD** at the top of **Widgets**. Changes there save immediately. In the editor they save with the layout. **Show only when Roblox is focused** hides desktop widgets and their controls while another app has focus. In-window widgets and the editor stay available.
- Drag the lower-right handle or use **−** and **+** to change size. **Pin** keeps the widget above other windows after saving. To move a locked widget, unlock it in its settings first.
- **Save layout** or **Ctrl+S** applies the draft and repositions toolbars around the saved widgets. **Cancel** or **Esc** discards it. Machy returns to its previous window or tray state. If a save fails, the editor keeps the draft open for another attempt.

### Desktop widgets

With Machy in a restored window, drag a card preview or a placed widget beyond the window edge and release. Drag it back into Machy to bring it inside. You can also select the reposition arrow in the gallery to bring an unlocked widget back. Desktop positions and pin settings survive a restart. If you disconnect a display, Machy fits the widget to an available work area.

On Windows, clicks, wheel scrolling and drags pass through the desktop bodies of **Mouse Motion**, **Keystrokes**, **Performance**, **Clock**, **Battery** and **Weather** to the app underneath. Drag the six-dot grip on a toolbar to move its widget or bring it back inside Machy. Right-click the grip to remove the widget. If the grip is dimmed, unlock the position in widget settings. When another widget covers the space above a meter, its toolbar turns vertically beside it and returns to the top when the space clears. The brief blur follows your motion blur setting. Reduce motion and Performance mode make the change instant. The Music Player stays interactive, including its controls, seek bar and drag gestures.

The three toolbar buttons open Machy, open that widget’s settings, and toggle **Always on top**. The theme accent highlights the pin when enabled. Desktop widgets stay active when you minimize Machy or send it to the tray. Quit Machy to close them all.

Input displays normally use Machy window events. When another app has focus, placed input widgets in a visible Machy window or on the desktop show mouse motion or the current state of W, A, S, D, Space and optionally left Shift across other apps, including while you type. Remove them to stop background input display. Minimizing Machy also stops its in-window input widgets. Machy does not save or send input history.

On Windows, Mouse Motion uses Raw Input to show physical mouse movement when a game hides or recenters the cursor. In menus, the dot follows the moving pointer. Devices that report only absolute positions and systems where Raw Input is unavailable rely on cursor movement, so a locked cursor can still leave the dot centered.

Desktop widgets and controls stay out of **Alt+Tab**. See [OneClient HUD research](oneclient-hud.md) for the design references. Machy does not inject anything into Roblox. Use windowed or borderless mode if exclusive fullscreen covers the widgets.

## Music Player

Start playback in an app that shares its current session with Windows. Machy shows the title, artist and available artwork at the bottom right. Windows chooses the current session, which can include browser videos. Missing controls are dimmed. For live streams or apps that do not share a timeline, seeking is unavailable.

- Drag the artwork, title or background to move the player. Machy saves the position relative to the window. Click the artwork or text to expand the floating card. The cover fills the card and fades into blur behind the controls. Drag either size to reposition it. Click again, use the top handle or press Escape to collapse it.
- Drag the player to the top bar and hold for two seconds. Release early or pull away to cancel. The title and controls settle beside Discord. Click the title to open the portrait popover below the bar. Click the title again, click outside, click the artwork or handle, or press Escape to dismiss it. Hold the docked title briefly, then drag down to pull out the mini player. Unlock the player first if its position is locked.
- Use previous, play/pause and next to control the source app. The filled part of the bar shows elapsed time. Click or drag anywhere on it to seek, or focus it and use the arrow keys.
- Open **Settings → Music Player** to control visibility, hiding on pause, scrolling titles and artist names, initial view, position lock, size and cover tint. Right-click the player to hide it or reset its position and unlock it. The player waits 1.5 seconds through gaps between tracks before shrinking and fading away. **Reduce motion** keeps this delay but skips the entrance and exit animations, scrolling and animated resizing.

The player is enabled by default and hides when there is no active track. Machy uses the Windows media session locally. It does not save track details or artwork. Minimizing Machy, sending it to the tray or switching off the player stops monitoring and leaves playback in the source app alone.

## Appearance

Open **Settings** to reveal a second sidebar. Choose **Appearance**, **Music Player** or **Roblox Player** to scroll to that section. The back arrow or Esc returns to your previous page. **Reduce motion** makes section changes immediate.

The navigation icons float in frosted groups. Select the Machy logo in the top left to expand the labels. Select it again or use **Esc** to collapse them. The page stays in place.

![Expanded floating navigation with a sample game](navigation.png)

In **Settings → Appearance**, choose **Classic**, **Ocean**, **Forest**, **Dune**, **Iris**, **Bloom**, **Snow** or **Mono**. Mono automatically uses dark highlights on light backgrounds and light highlights on dark backgrounds. Other themes remember your highlight colour. The Play button adapts to both preferences. Each colour theme has Light and Dark variants. Choose **System** to follow your operating system. You can also press **Ctrl+K** and enter a theme name to apply it.

**Snow** adds a frosted sky, snowy pines and a knit hat for Machi. Flakes drift behind the controls and pause when you hide or minimize the launcher. **Reduce motion** and **Performance mode** keep the scene still. Choose another colour theme to remove the winter decorations.

On **Home**, hover over either snowman to see it ready a snowball. Click to toss it at the other snowman, or use **Tab** to focus one and **Space** or **Enter** to throw. With motion reduced, snow lands on the other hat immediately.

The three previews use your chosen colours and cycle through the sidebar pages together. Use the arrows to step through them manually. Machy saves changes immediately. New preferences use Blue. Existing installations keep their saved mode and highlight.

**Settings → Appearance** also includes the launcher font, custom title, automatic colour cycling and window backdrop. Choose Solid, Mica, Acrylic or Blur. Acrylic shows through the darker navigation pills and translucent controls. The Acrylic strength slider adjusts the window tint. Zero disables blur. Windows controls the native blur radius and requires compatible transparency settings.

**Settings → Performance** turns off Machy motion blur and applies reduced motion without overwriting your previous settings. Turning performance mode off restores them. This affects Machy only. Your Roblox graphics profile stays the same.

During startup Machy prepares its first frames behind the loading screen. On PCs with at most two logical processors or up to 4 GB of installed RAM, Machy offers performance mode once unless motion is already reduced. Choose **Keep current settings** to decline.

**Motion blur** sets the strength of temporary blur on animated elements. Zero keeps movement sharp. Spotlight fades out on dismissal. The caret eases between nearby character positions over 96 milliseconds while native editing handles selection, composition and blinking. Windows controls system window animations.

When you navigate, the selected icon fills in and lifts briefly as the sidebar highlight moves to the new page. Lower pages enter from below and higher pages enter from above. **Reduce motion** makes navigation immediate and disables automatic preview rotation, slide transitions, icon motion, search, hover and wheel animations.

![The Appearance section of Settings](themes.png)

## Graphics and recovery

**Profiles → Profile FFlags** opens a separate card and shares the same 18 allowed flags as **Advanced → FastFlags**. Checked values override the corresponding Graphics controls until you change those controls. Performance requests graphics quality level 1 and reduced grass motion. Quality requests level 21 and native resolution. The global FPS limit stays separate. Existing edited flags are preserved.

**Max Quality** controls Roblox’s separate Maximum quality setting on builds that provide it. Quality defaults to On, Performance to Off and Balanced to Use global setting. Older installations with a managed global Maximum quality value retain it until you select an override. **Reset to defaults** in the Profile FFlags card restores the selected preset’s flags and Max Quality without changing the basic graphics controls. For custom profiles, reset clears manual flags and follows the global setting.

Machy writes a small set of graphics options to the selected version’s `ClientSettings\ClientAppSettings.json`. Roblox controls which options it accepts. Results vary by client version, game and hardware. Choosing Automatic leaves the corresponding settings to Roblox and any existing overrides.

Applied changes persist across launches, including launches outside Machy. To undo them, close Player and choose **Settings → Restore Roblox settings** before removing Machy. To keep them off, use Balanced and reset that profile to defaults. Restore applies to the detected version. For modded installations, restore each build and turn off any active packs and global overrides. It preserves unrelated JSON fields and skips overrides another tool changed after Machy wrote them. A malformed settings file stops the write.

Machy stores preferences, the last 50 activity entries and per-version recovery records under the current user’s local application data directory in `Lumio`. On Windows this is `%LOCALAPPDATA%\Lumio`. Keep the `overrides` and `asset-backups` directories until you have restored your settings. **Advanced → Activity → Clear history** clears the local activity list.
