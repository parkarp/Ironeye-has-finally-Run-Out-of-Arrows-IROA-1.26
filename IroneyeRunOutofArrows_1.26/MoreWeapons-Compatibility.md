# IroneyeRunOutofArrows and MoreWeapons v1.02

This download contains IroneyeRunOutofArrows and a local compatibility builder. Use the MoreWeapons v1.02 installation you already have. The builder does not download or modify MoreWeapons.

## Build the compatibility profile

Extract the ZIP. Open PowerShell 7.4 or newer in the extracted folder and run the command below with your own paths. The Smithbox folder is the Windows build folder containing `Andre.SoulsFormats.dll`, `ZstdNet.dll`, and `x64/libzstd.dll`. The game folder should contain the unmodified Nightreign regulation 1.03.5 and `oo2core_9_win64.dll`.

```powershell
pwsh -NoProfile -File .\Build-MoreWeaponsCompatibility.ps1 -MoreWeaponsPath 'D:\Mods\MoreWeapons v1.02' -GamePath 'D:\SteamLibrary\steamapps\common\ELDEN RING NIGHTREIGN\Game' -SmithboxPath 'D:\Tools\Smithbox\win-x64'
```

For Seamless Co-op, add `-SeamlessDll 'D:\Mods\SeamlessCoop\nrsc.dll'` to generate the co-op profile alongside the solo profile. The default leaves the save selection to ME3.

Open `MoreWeapons-Ready/IroneyeRunOutofArrows-MoreWeapons.me3` for solo or `MoreWeapons-Ready/IroneyeRunOutofArrows-MoreWeapons-SeamlessCoop.me3` for Seamless Co-op. Each profile loads the merged IROA files and the remaining MoreWeapons assets. The original standalone IROA profile also works on its own.

The generated profile uses local hard links for unchanged MoreWeapons files where possible and local copies otherwise. If you update either mod, build a fresh profile in a new output folder with `-Destination`. The builder checks for the supported game and MoreWeapons versions and stops if the inputs differ from the tested versions.
