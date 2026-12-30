<img src="media/logo.png" width="128" alt="R3PLAY logo">

# R3PLAY by EmptiedBankz
**A replay mod for Nuclear Option.** Record your flights in **multiplayer** and single player, watch them again from any angle, and turn them into a movie with the built-in editor.

![R3PLAY preview](media/preview.gif)

[**Download the latest version**](../../releases/latest)

## Features
- Record with one key in single player or on **any server you can join**, then watch it from the main menu
- Only you need the mod: it records on your own PC, so the server and the other players do not need it
- Spectate anyone: pick a player from the list, or open the game's own map and click any unit
- Pause, rewind, slow motion, reverse playback and loops
- **Built-in editor**: put scenes together with cuts, glides and fades, each with its own camera, speed, look and words on screen
- **Save as video**: export your edit as an MP4 with sound, up to 60 frames per second, always smooth
- Free, orbit, chase, cockpit, flyby and path cameras
- A **Director** camera that films your flight by itself: it follows your weapons to the target and shows enemies just before they fire
- Head tracking (TrackIR and similar) recorded and played back in the cockpit
- Working cockpit screens, engine and gun sounds, fires, damage, wrecks, destroyed buildings and flares
- **Tracking camera**: park the free camera by the runway, or fly it around, and it keeps looking at the plane you follow
- Camera paths that can follow a plane, camera smoothness and camera shake
- Nine looks, such as Cinematic, Golden, War film and Black & white
- Menus fade out while you watch and come back when you move the mouse
- Edits, camera paths and lights save themselves
- Studio lights, black bars, colour themes, and a key to hide everything for clean video

## Install
1. Install [BepInEx 5](https://github.com/BepInEx/BepInEx/releases) (the **win x64** version of 5.4, not 6) into your Nuclear Option folder. Start the game once, then close it.
2. Download `R3PLAY-1.2.1.zip` from [Releases](../../releases/latest).
3. Open the zip and drag its `BepInEx` folder into your Nuclear Option folder. In Steam: right-click the game, **Manage**, **Browse local files**.
4. Start the game. An **R3PLAY** button appears at the top right of the main menu.

To remove the mod, delete `BepInEx/plugins/R3PLAY`. Your recordings are in `R3PLAY Recordings` in the game folder.

## First recording
Press **I** in a mission to start, and **I** again to stop. Go back to the main menu, press **F8**, open **Library** and click **WATCH**.

A small **REC** light shows at the top middle while you record. To move it, open R3PLAY with **F8** during the recording and drag it with the mouse.

## Make a movie
1. Open a recording, press **F8** if the menus are hidden, and open **EDIT**.
2. Pause where a scene should start, pick a camera and press **V**. Do that for every scene. Click a scene to change its look, speed, words or how it starts.
3. Press **P** to play your edit. Your edit saves itself with the recording.
4. Open **VIDEO** and press **SAVE VIDEO** to get an MP4 with sound, in `Videos\R3PLAY`. Without scenes it saves the whole recording, or your loop, with the camera you see.

The replay plays slowly while it saves, but the video is smooth. Press **Esc** to stop. It uses the video encoder in Windows, so there is nothing else to install (Windows N needs the Media Feature Pack).

## Keys
| Key | Action |
|---|---|
| F8 | Open or close R3PLAY |
| I | Start or stop recording |
| F6 | Drop a marker while recording |
| Space | Play or pause |
| Left / Right | Skip back / forward |
| , / . | Back / forward one frame |
| - / = | Slower / faster |
| Backspace | Play backwards |
| [ / ] / \ | Loop start / loop end / clear loop |
| M | Open or close the map, then click a unit to spectate it |
| Page Down / Page Up | Next / previous player |
| 1 to 7 | Free, Orbit, Chase, Cockpit, Flyby, Path, Director camera |
| K | Add a camera path point |
| V | Add a scene to your edit |
| P | Play or stop your edit |
| T | Tracking camera: the free camera keeps looking at who you follow |
| Z / X | Tilt the free camera |
| Ctrl + mouse wheel | Zoom |
| F10 | Hide or show everything |
| B / L / N | Black bars / studio lights / sound |
| Hold right mouse | Look around, or move the plane in the picture while tracking |
| Mouse wheel | Zoom, or free camera speed |
| W A S D, Q / E, Shift | Move the free camera, down / up, faster |

The keys can be changed under **SETTINGS**, **KEYS** in R3PLAY, except the mouse and free camera controls.

## Good to know
- Made for Nuclear Option **0.35**. A game update can break it until R3PLAY is updated.
- Recordings made on a server contain the names of the other players. Keep that in mind when you share one.
- Mods that add aircraft or weapons can stop you from joining normal servers ("Incorrect version"). R3PLAY does not do that.
- The radar screen in a replay is approximate. Jammer charge and the targeting and landing cameras are not recorded.

## Something broken?
Open an [issue](../../issues) and say what you did and what happened. Attach `BepInEx/LogOutput.log` from the game folder. Look through it first: it can contain your player name and folder paths.

## Build it yourself
`dotnet build src/R3PLAY.csproj -c Release -p:GameDir="<your Nuclear Option folder>"`

R3PLAY is a fan-made mod and is not connected to the developers of Nuclear Option.
