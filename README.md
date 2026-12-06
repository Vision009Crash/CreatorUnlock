# CreatorUnlock

A BepInEx mod for School of Dragons that adds hidden and chest-only hair, faces, face paint and scars to the character creator.

## How it works

When you open the creator, the mod loads the item list from the server: everything in the SoD stores plus what's inside chests and bundles. Items that fit the tab you're on get added to the end of the list. The game still handles the gender filter and icons, so they work like normal items.

Want items that aren't in any store or chest? Put their IDs in `BepInEx/config/CreatorUnlock/extra_items.txt`, one per line.

By default it only works when making a new character. You can change that in `BepInEx/config/vision009crash.creatorunlock.cfg`.

## Install

Extract the zip into the game folder, so you get `BepInEx/plugins/CreatorUnlock.dll`. Needs BepInEx 5.
