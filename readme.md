Solar Tracker (updated for current Space Engineers)
===================================================

A script mod for Space Engineers that adds a **Sun Sensor** block (small and large grid). Name the
sensor after one or two rotors or hinges and it turns them so the sensor, and anything built with it,
keeps facing the sun.

Credit and origin
-----------------

This mod was written by **midspace** and published as
[Midspace's Experimental Solar Tracker](https://steamcommunity.com/sharedfiles/filedetails/?id=380993690)
(Steam Workshop item 380993690). The original source is at
<https://github.com/midspace/Space-Engineers-Solar-Tracker-mod>, and its full commit history is kept in this
repository. All credit for the design, the sun position maths and the tracking logic goes to midspace.

The original repository has no licence file, so its code remains under midspace's copyright. This copy is
kept for personal use with a current game version. Ask midspace before publishing it to the Steam Workshop
or redistributing it. See [NOTICE.md](NOTICE.md).

Using it in game
----------------

1. Build a **Sun Sensor** (it is in the Large Blocks and Small Blocks categories and looks like a camera).
2. Put it on the part that should face the sun, pointing the same way as your solar panels.
3. Rename the sensor with `/AT` followed by the names of the rotors or hinges to drive, in square or round
   brackets:
   * One axis: `Sun Sensor /AT [Rotor Yaw]`
   * Two axes: `Sun Sensor /AT [Rotor Yaw] [Hinge Pitch]`
4. The sensor must be powered and working, and its owner must have access to the rotors.

Solar panels have a small extra: add `Az:0 El:0` to a solar panel's name and tick *Show on HUD*; the numbers
are updated with the sun's angles relative to that panel.

Working with the code
---------------------

Space Engineers compiles the scripts itself when a world loads, so no build is needed to play. To test local
changes, link the mod folder into the game's local mods folder (run a command prompt as Administrator):

```
mklink /J "%AppData%\SpaceEngineers\Mods\midspace.SolarTracker" "<path to this repo>\midspace.SolarTracker"
```

Then in the game choose **Load Game → Edit Settings → Mods**, add *midspace.SolarTracker* (local), and load
the world. The junction can be deleted in Explorer like a normal folder.

`SolarTracker.csproj` is for editing with IntelliSense and for checking the code before starting the game. It
references the game DLLs from `Bin64` and runs the MDK2 whitelist analyzer, so anything the game would reject
shows up as a build error:

```
dotnet build
dotnet build -p:SpaceEngineersBin64="D:\SteamLibrary\steamapps\common\SpaceEngineers\Bin64"
```

Keep to C# 6 syntax, because that is what the game compiles mods with.
