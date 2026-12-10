# SupraNova – Handoff tasks for Grok bot

Claude writes tasks here; Grok bot does them and ticks them off. Claude reviews the result.

## Rules (read first)
- **Do NOT edit** anything in: `Assets/CozyBeach/Editor/`, `Assets/CozyBeach/Shaders/`, `Assets/CozyBeach/Scripts/`,
  `Assets/CozyBeach/Looks/`, or the scenes `CozyBeach.unity` / `CozyIsland.unity`. Claude owns those.
- Only create / change files inside the folders named in your task (usually `Assets/CozyBeach/Art/`, `Reference/`, `Handoff/`).
- When a task is done: tick it, add one line under it saying what you made and where, and note any problems.
- If something in a task is unclear, write the question under the task and stop. Don't guess.

## Tasks

### 1. [ ] Collect the reference screenshots
Download every image from the Google Drive folder "Screenshots"
(https://drive.google.com/drive/folders/1gFHXA22Y4Hxg90H8oMa2oh0JBsONhHG8) into `SupraNova/Reference/`.
Keep the original file names. Don't overwrite the 4 images already there.

### 2. [ ] Build the vegetation and rock assets
Follow `Handoff/ASSET_SPEC.md` exactly, assets **A → H in order**. Do A (soft conifer trees) first and stop for review
before continuing: put a side-by-side screenshot in `Handoff/screens/` and tick "A done, waiting for review" here.
