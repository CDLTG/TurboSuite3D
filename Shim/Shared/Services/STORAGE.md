# ExtensibleStorage — dev procedures

The **rules** for changing a schema (sibling schema vs. replacement GUID, JSON payloads, the `SaveEntity` chokepoint, the storage-generation guard) live in CLAUDE.md, "ExtensibleStorage Schema Changes". This file holds the hands-on procedures for when a dev build has left bad data in a file. Never test any of this in a firm template: a template's `DataStorage` reaches every job created from it.

## Delete one store

Delete only the `DataStorage` elements carrying a **named** schema GUID. Never delete every `DataStorage` in the document: that wipes DMX/DALI, room order, driver links, module locks and other vendors' stores.

In a RevitPythonShell / pyRevit one-shot:

1. Collect `FilteredElementCollector(doc).OfClass(DataStorage)`.
2. Keep those whose `GetEntitySchemaGuids()` contains the target GUID.
3. Delete them in a transaction.
4. Restart Revit, so cached `Schema.Lookup` results clear.

On a workshared central the stores must be borrowable, so have their owners sync first.

## Un-stamp a project

Use this when a dev build raised a real project's storage generation, or after a rollback across a generation bump (see PUBLISHING.md, "Rollback"). An older build refuses ES saves in a project stamped by a newer generation (`StorageSaveOutcome.Blocked`).

Run the same recipe as above with the stamp schema GUID `9ef91f83-68e1-47ba-9f29-2a05e34b0abe` (`StorageGenerationService`). The stamp is append-only and read as the max over all stamps, so delete every element carrying it.

## See what a file holds

An ES inventory probe lists every `DataStorage` and labels it current or legacy against every schema GUID ever shipped. It lives in git history at `119075b:Shim/Spike/SpikeCommand.cs`. Restore it into TurboSpike (`Shim/Spike/SpikeCommand.cs`) when needed.
