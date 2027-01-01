# DCM Play

![The song window with the menu for the stage](screenshot.png)

A small song window that plays dances with their music, face and camera. It works by itself, or on top of DanceCameraMotion (DCM) and adds what DCM lacks:

- **Songs are found by themselves.** Put a folder with music and a dance anywhere under DCM's `song` folder. No list to write.
- **MMD dances (`.vmd`) play directly**, made for each maid's own height, legs and arms.
- **One window to pick and play**, with search, favorites, sorting, shuffle, a time slider and a small bar for watching. The next song is made ready while one plays.

With DCM installed, DCM still does the camera, face and effects. Its own window and your own lists work as before, and its files are not changed.

Also runs in COM3D2.5 (tried with 3.49.7), there without DCM; build it with `-GameRoot` pointing at that game.

## Without DCM

The plugin reads the same lists and folders and plays the songs itself. `Player` in the settings: `Auto` uses DCM if it is there, `Own` never does.

| Played | Left out |
|---|---|
| music (`.ogg`, `.wav`), dances (`.vmd`, `.anm`), face and lips (`.vmd`), camera (`.vmd`), several maids and their places, start and end time, all offsets | what only DCM's lists can ask for: costumes, items, particles, videos, lights, poses from `.csv` |

- Songs are looked for in `SongFolder` (settings): a folder with `song` in it, and `songList` if you have lists. Empty: DCM's folder if it is still there, else `DcmPlay` in the game's folder.
- Mouth sounds that overlap are added up in every frame, so the lips do not close between two of them.
- The camera stays at least 10 cm above the floor the maids stand on.
- As many maids dance as are in the room, in their order; parts nobody is there for are left out.

## Use

Put `COM3D2.DcmPlay.dll` in `BepInEx\plugins`. `Left Alt + [` or the note icon in the gear menu opens and hides the window; the dance goes on. The gear menu icon needs COM3D2.API, which is optional.

- Click a song to play it, click it again to pause. While a dance is being converted the song before goes on.
- Each song shows its title and, under it, who shared or traced the dance (see *Who made it*).
- The three dots of a song open **Camera and timing**, **Song information** and its folder. They are coloured when you changed something for that song.
- **Stage**: the three dots at the top choose one room for all songs, the three dots of a song one for that song. It is put up when the song starts, and the room from before comes back after the last song. The list has your own rooms (see *Meow Rooms*) and the game's stages.
- The three dots at the top have what is for all songs: colours, hiding, camera height, DCM's own songs, looking for new songs, and DCM's window.
- **Pictures:** pause, and a camera button appears next to the play button. Lit, the song holds the camera; click it and the mouse moves it, as in the rest of the game. Another click, or going on, gives it back to the song. The eye hides the window meanwhile.
- While a dance is on, the window goes away after three seconds without the mouse on it, and comes back when the dance is paused or over. Before that, move the mouse and click the eye that appears, or press the key. *Hide while dancing* at the top switches this off; the eye at the top (also on the small bar) sends the window away at once.
- The arrow at the top makes the window a small bar. Both stay where you drag them.
- "All lists" opens a menu to show one song list only. Search, next and shuffle stay inside it. Songs found by the plugin are a list of their own. The songs that came with DCM are only in their own lists, unless you switch them on.
- The lines next to it change the order: as in the list, by title, by artist.
- Shuffle goes through all songs in a random order. The button right of *next* chooses what follows a song: nothing, the next one, or the same again.
- Entries that differ only in camera or version are one song. The camera button above the controls switches between them, and the choice is remembered.
- A `cover.jpg` or `cover.png` in the song folder is shown as its cover.

Settings: `BepInEx\config\com3d2.dcmplay.cfg`. Written files: `BepInEx\cache\DcmPlay` (converted dances, 1000 MB at most, and `found.xml`), safe to delete; favorites and changes to songs are in `BepInEx\config\com3d2.dcmplay.favorites.txt`, `com3d2.dcmplay.songs.txt`, `com3d2.dcmplay.cameras.txt` and `com3d2.dcmplay.stages.txt`. `PauseKey` and `NextKey` in the settings are empty until you choose keys. Tested against DCM 7.9.6; with a DCM it does not know, the plugin changes nothing and says so in the log.

## Who made it

DCM's lists have no place for names, so DCM Play reads one more line in a `<song>`. DCM itself skips it. Everything is optional:

    <song label="My song" type="song">
      <info artist="who shared or traced the dance" face="..." camera="..." music="..." link="https://..." note="..." />

`artist` is the second line in the window, and can be searched and sorted. The others are shown in *Song information*. Without it, songs in a folder `VMD\<person>\<song>` get that person as artist. A camera's author is also read from `[Camera NAME]` at the end of the label or `by NAME` in the file name, and shown on the camera button.

## Camera and timing

| Setting | What it does |
|---|---|
| Fit camera to maid height (three dots at the top) | For all songs with an MMD camera (`wneMotion`). Such cameras are made for a model whose head bone is at 1.38 m; the default maid's is at 1.48 m. Camera and target are scaled to the tallest dancing maid |
| Camera distance | Moves the camera straight back or closer, in percent of its distance to the maids |
| Camera height | Moves it up or down |
| Dance after music | Moves dance, face, camera and effects together against the music, in seconds |
| Camera after dance | Moves only the camera in time |

Distance, height and camera time belong to one version of a song, the music time to all its versions. They come on top of what the song list says, for example `<cameraPositionOffset z="0.5" />`. With "Dance after music" above 0 the first part of the music is skipped, below 0 the first part of the dance.

In a small room a camera that is farther away can end up behind a wall.

## How songs are found

A folder counts when it has an `.ogg` or `.wav` and a dance. The purpose of a `.vmd` is read from its content:

| Role | Rule |
|---|---|
| Music | the largest audio file |
| Dance | a `.vmd` with body movement, otherwise the largest `.anm`. Several of the same length: one maid each |
| Camera | any `.vmd` with camera keys. Several: one entry per camera |
| Face | the `.vmd` with most face keys that is not a dance, otherwise the dance itself |
| Lips | a face file with lip, mouth, リップ or 口 in its name |

A folder named in one of your lists is left alone, so write an entry by hand when you want start times, offsets or another choice. Two versions of a dance in one folder cannot be told apart: only the longest is used.

    <customAnimation>dance.vmd</customAnimation>     <!-- also works in your own lists -->

DCM's piston and combined poses still need an `.anm`.

## Check

    ..\build.ps1 DcmPlay -Test                 # patches the installed DCM in a separate process, game not started
    python ..\tools\mono.py DcmPlay real       # lets DCM read every song folder it has, without your lists
    build\Songs.exe <DanceCameraMotion folder> <list.xml> ...   # compares detection with lists written by hand

## Converter

The same code as a program, for the default body:

    .\build.ps1
    build\VmdToAnm.exe dance.vmd [dance.anm]

An existing file is never replaced. `-plain` copies rotations only, which gives the same upper body as the Blender + Auto-Rig Pro route.

## What it does

1. `Vmd.cs` reads bone keys, Bezier curves and the IK on/off switches.
2. `Dancer.cs` poses the MMD reference skeleton: parents, append bones, leg and toe IK.
3. `Maid.cs` copies the rotations to the maid, then corrects hips, feet and hands for her proportions. Corrections are smoothed over time so joints do not snap.
4. `Anm.cs` writes the layout the game uses for its own poses. Twist, hip and breast bones are left to the game.
5. `Wrist.cs` works while a dance plays, also for `.anm`: the game loses the turn of the forearm when a hand is bent at a right angle and the arm jumps. Setting `Maid / SmoothWrists`.
6. `View.cs` lets go of the camera while a song is paused, and gives it back to the song.
7. `Ending.cs` keeps the picture bright until a song is over; DCM alone darkens its last seconds while the maids still dance. The screen is only black for the moment the next song loads. It also ends a song when DCM misses its end after a hitch.

`build\Measure.exe dance.vmd` prints contact errors in cm, before and after correction.

## Limits

- Camera and timing work for songs with their own music file (`type="song"`), and distance, height and camera time only with a camera that is played by DCM's timeline (`wneMotion`).
- The body is measured when the dance starts. Changing sliders during a dance has no effect until the next start.
- With several maids of different heights, steps are as long as each one's legs, so distances between them change a little.
- `.vmd` for men uses the default body.
- No collision: hands can still pass through chest or thighs.
- Sitting with the hands on the floor is only about as good as before, because the maid's back is much longer than the MMD model's.

## Motions, music and support

No motion, camera or music comes with this plugin. What you play with it is your own choice and your own responsibility: read the terms of whoever made the `.vmd`, the model and the song, above all before you share a file, a picture or a video. The author of this plugin does not answer for how such files are used and gives no help with trouble that comes from it, nor with finding files.

Welcome are reports about the plugin itself: a dance that looks wrong, twisted or jumping joints, feet or hands in the wrong place, face, camera or music out of step, errors in the log. Say which song it is, at what time it happens and which version you use, and add a picture if you can. Please do not attach the motion file unless its maker allows that.

## Credits

- **DanceCameraMotion (DCM)**, by its author: the plugin that brought dances with camera and face to this game, and the reason this one exists. Its song lists and folders are read as they are, and many pairs in `Faces.txt`, which says which face of the maid stands for which MMD name, are the ones DCM uses. No code of DCM is in here and DCM does not come with this plugin. Get it from where its author puts it, and read its ReadMe.
- `Rig.txt` holds numbers only: where the bones of two bodies are. They were measured on *Tda式初音ミク・アペンド* by Tda (Hatsune Miku Append © Crypton Future Media, INC.) and on the CM3D2 body by KISS. No part of either model is in here. The MIT licence covers the code, not these two models; get them from their makers and keep their terms.
