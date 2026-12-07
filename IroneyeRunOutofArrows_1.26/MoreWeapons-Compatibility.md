# IroneyeRunOutofArrows and MoreWeapons v1.02

This download contains IroneyeRunOutofArrows and a local compatibility builder. Use the MoreWeapons v1.02 installation you already have. The builder does not download or modify MoreWeapons.

## Build the compatibility profile

Extract the ZIP. Open PowerShell 7.4 or newer in the extracted folder and run the command below with your own paths. The Smithbox folder is the Windows build folder containing `Andre.SoulsFormats.dll`, `ZstdNet.dll`, and `x64/libzstd.dll`. The game folder should contain the unmodified Nightreign regulation 1.03.5 and `oo2core_9_win64.dll`.

```powershell
pwsh -NoProfile -File .\Build-MoreWeaponsCompatibility.ps1 -MoreWeaponsPath 'D:\Mods\MoreWeapons v1.02' -GamePath 'D:\SteamLibrary\steamapps\common\ELDEN RING NIGHTREIGN\Game' -SmithboxPath 'D:\Tools\Smithbox\win-x64'
```

For Seamless Co-op, add `-SeamlessDll 'D:\Mods\SeamlessCoop\nrsc.dll'` and `-Savefile 'NR0000.co2'` if that is the save selected in your co-op profile. Omitting `-Savefile` leaves it unset.

Open `MoreWeapons-Ready/IroneyeRunOutofArrows-MoreWeapons.me3` directly with ME3. Launch that profile by itself. It already enables both mods, with the five shared assets merged once and the remaining MoreWeapons assets loaded separately. The original standalone IROA profile is still available for playing without MoreWeapons.

The generated profile uses local hard links for unchanged MoreWeapons files where possible and local copies otherwise. If you update either mod, build a fresh profile in a new output folder with `-Destination`. The builder checks for the supported game and MoreWeapons versions and stops if the inputs differ from the tested versions.
