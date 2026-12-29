# Changelog

## 2.1.13
- Fixed: opening the compost bin and taking the compost out only reacted to a very quick tap of the key. A slower press works, too, now.
- Fixed: with something to pick up right at the bin, one press could pick it up and use the bin as well. The item goes first now.

## 2.1.12
- Fixed: starting a new game or loading a save from the death screen (or a save from the pause menu) could carry things over from the old world, like the compost in your pot.

## 2.1.11
- Fixed: a compost bin built on a raft or houseboat stayed behind when the raft moved, and the raft got stuck on it. It now goes along with the raft like the game's own furniture, and the raft no longer runs into it.
- Old saves: a bin built on a raft with an older version goes along with the raft from now on, and keeps its compost.

## 2.1.10
- Runs only on the official RedLoader. On the Modstoke loader it now stays off and says so in the log: "This mod requires official RedLoader, you can install it using the SOTF Mods Launcher at https://sotf-mods.com/launcher".

## 2.1.9
- Fixed: compost bins stayed standing when you quit to the title and loaded another save, started a new game or joined a server without closing the game. They never got into a save.

## 2.1.8
- Fixed: compost bins appeared in the ending cutscene. The blueprint templates were left visible at the centre of the map, where the game stages that cutscene.

## 2.1.7
- Multiplayer: a guest's own save no longer keeps a copy of the host's watered or composted soil, so it no longer turns up in another world.

## 2.1.6
- Multiplayer: a player joining asks the host again (a few times) until everything has arrived, instead of missing it when the first answer gets lost.
- Multiplayer: feeding a compost bin, taking compost and throwing compost as a guest can no longer lose items when a network message gets lost. The request is sent again, never applied twice, and the items come back if the host never answers.
- Multiplayer: large gardens are shared in smaller parts over several frames, so nothing gets dropped.
- Multiplayer: fixed the "exception thrown while handling lost packet" errors that could fill the log during heavy network traffic.
- The host and every player need this version (the network messages changed).

## 2.1.5
- Water Wells 2.1.0 no longer has troughs, so beds no longer look for one. Rain catchers water them as before.

## 2.1.4
- Works with Water Wells 2.0.0: a well trough within 4.5 m of a patch waters it like a rain catcher, using half a bucket each time. The trough does not water anything while it is frozen in winter.

## 2.1.3
- Works on dedicated servers: install it on the server and on every player. The server now loads the mod, tills the beds players ask for, keeps the soil wet and rich, grows the plants faster, finishes the compost, restores saved beds and bins once its ground is loaded, and answers every player's watering, composting and filling in.

## 2.1.2
- Fixed a short hitch when pouring water.
