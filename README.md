# BDX Market Reader

Built for the [BDX app](https://bdx.gg/app).

When you open the Central Market in Black Desert Online, the reader picks up the items and silver in your warehouse. Listed items and silver reserved for buy orders are excluded.

## Why does Windows ask for administrator permission?

The reader uses Event Tracing for Windows (ETW) to read the warehouse data the game receives. Only the reader needs administrator permission. BDX runs as usual.

The reader processes the data in memory and stops as soon as it reads your warehouse or after 60 seconds. It doesn’t send network requests, read game memory, or save trace files.
