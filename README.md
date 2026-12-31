# Programs Hub v2.0

Programs Hub v2 is a Windows desktop application built with Rust, Tauri, Svelte,
and TypeScript.

The default application window is 1280 x 720 pixels.

## Development

Prerequisites:

- Node.js LTS
- Rust stable with the MSVC toolchain
- Microsoft C++ Build Tools with the MSVC and Windows SDK components
- Microsoft Edge WebView2 Runtime

Install the frontend packages and start the desktop app:

```powershell
npm install
npm run tauri:dev
```

Create a Windows installer:

```powershell
npm run tauri:build
```

The previous application is preserved locally in `.OLD` while the v2 rewrite is
underway.

The Office, PC Specs, Settings, Activation, and other tool panels are waiting for
your design direction and have not been reworked yet.

## Adding apps

The app catalog lives in one place: `src/catalog.json`. Copy the disabled
`my-program` object, give it a unique `id`, set `enabled` to `true`, choose a
category, and fill in the HTTPS installer URL and filename. Put its icon under
`public/icons/` and update `iconPath`. The **Add app** button in the interface
copies a ready-to-edit entry. `.exe` and `.msi` files are started after download;
other file types are downloaded to the Windows Downloads folder. Rebuild the
desktop app after changing the catalog.
