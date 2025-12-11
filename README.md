# Haldor Trading Overhaul

Haldor Trading Overhaul replaces Haldor’s vanilla trade list with JSON driven buy and sell configs.  
It also adds a full sell panel next to the vanilla style buy panel, with controller support and proper coin handling.

## Features

1. Fully configurable buy and sell lists driven by JSON files.
2. Buy trades loaded from `HaldorOverhaul.haldor.buy.json`.
3. Sell prices loaded from `HaldorOverhaul.haldor.sell.json`.
4. Custom sell panel cloned from the vanilla store UI and positioned to the side of the buy panel.
5. Controller support for navigating both panels and selling with the gamepad.
6. Uses reflection to stay resilient across Valheim updates and avoid hard dependencies on internal UI types.

## Requirements

1. Valheim (current PC version).
2. BepInEx pack for Valheim (for example `denikson-BepInExPack_Valheim-5.4.2200`).

## Installation

1. Install BepInEx for Valheim.
2. Extract the contents of this mod into your `BepInEx/plugins` folder.
3. Ensure the folder contains the compiled `HaldorOverhaul.dll`, `manifest.json`, and this `README.md`.

On first run the mod will generate default config files in the BepInEx config folder.

## Configuration

The mod reads its configs from the standard BepInEx config directory.  
By default the files are:

- `BepInEx/config/HaldorOverhaul.haldor.buy.json`
- `BepInEx/config/HaldorOverhaul.haldor.sell.json`

Each entry has the form:

```json
{
  "prefab": "Wood",
  "stack": 50,
  "price": 25,
  "requiredGlobalKey": "defeated_eikthyr"
}
