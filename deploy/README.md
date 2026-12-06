# deploy

The files the deploy workflow (`.github/workflows/deploy.yml`) uses when it puts a new version on the server. The app itself is built and published by the workflow; nothing here is part of the app.

| File | What it does |
|---|---|
| `app_offline.htm` | The "we're updating" page shown while the new files are uploaded. It stops the app so its files are not locked, and is self-contained because the app is down |
| `site_health.py` | Asks the live site, through `/health`, whether a deploy is needed, waits until no review is running, and waits until the new version has started |
| `verify-upload.py` | Checks after the upload that every file of the build is on the server with the same size, and uploads again any that differ |

How a deploy runs, step by step, is on [wiki page 17](../docs/wiki/17-operations-and-deployment.md), under "Deployment".
