# MechBay · Quick start guide

[Back to overview](../README.md#english) · [Deutsche Anleitung](Anleitung.md)

## Get started

1. **Start MechBay.** Download MechBay for Windows from [Releases](https://github.com/b0rnkilla/MechBay/releases). If you downloaded a ZIP file, extract it first. Run `MechBay.exe`.
2. **Select the game.** In Settings, click **Select MechWarrior.exe…** (**MechWarrior.exe auswählen …**) and open the file in your game folder.
3. **Connect Nexus.** Paste your [personal API key](https://www.nexusmods.com/settings/api-keys) into **Personal Nexus API key** and click **Apply** (**Übernehmen**).
4. **Link your mods.** Select an installed mod and click **Link Nexus file**. For a new mod, click **Add mod**.
5. **Check for updates.** Click **Check updates**. Leave **Check for updates at startup** enabled to run this check automatically.

Switch between English and German in the top right of the main window. The gear opens Settings.

## Where do I find the game and my API key?

**Game folder.** Steam usually puts `MechWarrior.exe` in `…\Steam\steamapps\common\MechWarrior 5 Mercenaries`. MechBay uses this file to locate the game. The `MW5Mercs\Mods` subfolder must exist.

**Nexus.** Sign in to [Nexus Mods](https://www.nexusmods.com/settings/api-keys) with your free account. Scroll down to **Personal API Key**, generate a key if needed and copy it. MechBay encrypts the key for your Windows account. Never share it. **No Premium membership required.**

The [Nexus API policy](https://help.nexusmods.com/article/114-api-acceptable-use-policy) describes personal keys as intended for private use and testing.

## Which file should I choose?

Paste the Nexus link or enter the ID after `/mods/`. Click **Load files** and choose the matching main or optional file.

- **Already installed?** Select your exact version. Use **Show older versions** if needed. Confirm the match and click **Link file**.
- **New mod or update?** Click **Add to queue**. **Queued** means the download is still pending.

## How do I install mods?

**Install manually.** Stay in read-only mode, choose **Manual download** on Nexus and follow the mod author’s instructions. Then update the file link in MechBay.

**Install with MechBay.** Close MW5. In Settings, enable **Allow changes to the game folder for this session** and click **Apply**. Under **Downloads**, select the file and click **Confirm download**.

- **Already have the archive?** Click **Select archive…** and open the downloaded file.
- **Downloading directly from Nexus?** First choose **Enable nxm:// for MechBay** in Settings. Windows will send Nexus mod manager links for all games to MechBay, even after this session. Click **Open on Nexus**, keep the MechBay dialog open and choose **Mod manager download** for the selected file. Confirm the browser prompt.

Check the version and destination folder, then click **Install**. Enable the mod if needed. MechBay returns to read-only mode the next time you start it.

## Load order and co-op

With changes enabled, drag a mod up to give it higher priority. Review **Conflicts** and click **Apply**. Under **Profiles**, export your `.mw5profile` file and share it with your lance. Each player downloads the mods separately.
