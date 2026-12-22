# CouchCat Core

Building blocks that every other CouchCat package may use. Core depends on Unity only, never on another package.

Status: complete for now. Net starts using these types in [issue #14](https://github.com/yeet-yildiz/couchcat-unity-plugins/issues/14); it already uses the byte codec.

## What's inside (`CouchCat.Core`)

| Type | What it's for |
| --- | --- |
| `SafeEvent`, `SafeEvent<T>` (up to three arguments) | Events where a subscriber that throws is logged and the others still run |
| `ReentrancyGuard` | Stops a method from running again while it is still running |
| `ContentKey` | Identifies content by the 64-bit hash of its string id, the same on every machine and in every build |
| `IContentResolver<T>` | Finds content by its key |
| `IContentCatalogInfo` | Supplies the catalog hash, to compare content between machines or with a save |
| `XxHash64` | The hash behind `ContentKey` |
| `IByteWriter`, `IByteReader` | Write and read values as bytes. Net's `INetWriter` and `INetReader` extend them |
| `PooledByteBuffer` | An in-memory writer and reader that reuses its memory |
| `ByteReadException`, `ByteWriteException` | Bad data, and values that must not be written |
| `Teardown`, `TeardownReason`, `RunOn` | The cleanup steps of one session, run once when it ends or moves to another machine |
| `Log` | Console messages as `[Tag] SIDE \| message`, once-only messages, and verbose ones that compile away |
| `ISnapshotSource` | Something whose whole state can be captured as bytes and restored |

The XML docs on each type are the exact contract.

## Events

Keep the `SafeEvent` private and expose a normal C# event, so only the owner can raise it:

```csharp
private readonly SafeEvent<Player> joined = new SafeEvent<Player>();
public event Action<Player> Joined { add => joined.Add(value); remove => joined.Remove(value); }

joined.Invoke(player);
```

It subscribes and unsubscribes like a C# event. `Invoke` calls the subscribers there were when it started, so one that is removed meanwhile is still called by that `Invoke`.

## Content keys

```csharp
[SerializeField] private string id;   // "item.crowbar": what an asset stores
private ContentKey key;               // never serialized

public ContentKey Key => key.IsValid ? key : key = ContentKey.FromId(id);   // computed once
private void OnValidate() => key = default;                                 // the id was edited
```

- `FromId` throws on an empty id, which every new asset has. So compute the key when it is first used, not in `OnEnable`.
- Ids are compared exactly, so `Item.crowbar` is a different key. Renaming an id after release breaks saves that use it.
- Send and save `ContentKey.Value`. The hash never changes: tests pin it to known values.
- Whoever builds a catalog must report two ids that get the same key.

## Bytes

```csharp
private readonly PooledByteBuffer buffer = new PooledByteBuffer();   // keep one, Dispose it at the end

buffer.Reset();
buffer.WriteString(playerName);
buffer.WriteVector3(position);
Store(buffer.Written);             // valid until the buffer is used again

buffer.Load(data);                 // copies the data
string name = buffer.ReadString(32);
Vector3 at = buffer.ReadVector3();
```

- Read in the order you wrote. Nothing in the data says what type comes next.
- Reads are safe on untrusted data: truncated, oversized or malformed data throws `ByteReadException`, and strings and byte arrays always have a limit.
- NaN and infinity are refused in both directions. For "not set", write a flag.
- The format never changes: a test pins the bytes of every type.
- To throw your own exceptions, derive from `PooledByteBuffer` and override `CreateReadError` or `CreateWriteError`.

## Teardown

```csharp
// when the session starts
if (active) return;                                // also while it is ending
active = true;
teardown = new Teardown(++generation);

// while it runs, each system adds its own cleanup
session.Teardown.Add(RunOn.Always, queue.Clear);   // belongs to this machine
session.Teardown.Add(RunOn.Ended, DeleteRunSave);  // ends the session for everyone

// when it ends
if (!active || teardown.HasStarted) return;        // a step may try to end it again
teardown.Run(TeardownReason.Ended);                // still active, so a new session can't start yet
active = false;
stopped.Invoke();                                  // a handler may start the next session here
```

- On `TeardownReason.Migrating` the session continues on another machine, so the `RunOn.Ended` steps are skipped.
- Steps run in reverse order. One that throws is logged, and the others still run. A combined delegate (`a + b`) is one step.
- Keep the finished teardown until the next session starts. A step added to it late runs at once (or is skipped, if it isn't for that reason), so nothing set up late is left behind.

## Logging

```csharp
Log.Side = "HOST";                                      // set by whoever runs the session
Log.Warning("Net", "Player left early.");               // [Net] HOST | Player left early.
Log.Once(LogType.Error, "Net", "No handler for Ping."); // once, however often it is called
Log.Verbose("Net", $"tick {tick}");                     // gone unless COUCHCAT_VERBOSE is defined
```

- Give `Once` a constant message. One with changing values in it is logged every time.
- To see `Verbose` messages, add `COUCHCAT_VERBOSE` to the scripting define symbols in Player Settings.

## Snapshots

`ISnapshotSource` is what a save system stores without knowing what is inside:

```csharp
public void Capture(IBufferWriter<byte> output)
{
    buffer.Reset();                    // a PooledByteBuffer
    buffer.WriteByte(Version);
    buffer.WriteInt(points);
    output.Write(buffer.Written);      // using System.Buffers;
}

public void Restore(ReadOnlySpan<byte> data)
{
    buffer.Load(data);
    if (buffer.ReadByte() != Version) throw new ByteReadException("Unknown version.");
    points = buffer.ReadInt();         // several values: read them all first, then assign
}
```

`Restore` is all or nothing: if it throws, the state must be as it was.

## Rules

- **Main thread only:** `SafeEvent`, `ReentrancyGuard` and `Teardown`. None is a lock. Content keys, hashing and `Log` work on any thread. A `PooledByteBuffer` works on any thread, but only one at a time.
- **No allocations** in `Invoke`, `TryEnter`, repeats of `Log.Once`, comparing keys, or `FromId` for ids up to 256 UTF-8 bytes, and none in a `PooledByteBuffer` that has already grown to the size you need, except for the results of `ReadString` and `ReadBytes`. Subscribing and unsubscribing allocate.

## Install

Add to your game's `Packages/manifest.json`, with `<tag>` replaced by a release tag from [Releases](https://github.com/yeet-yildiz/couchcat-unity-plugins/releases):

```json
"com.couchcat.core": "https://github.com/yeet-yildiz/couchcat-unity-plugins.git?path=/Packages/com.couchcat.core#<tag>"
```

There is no release yet. Until the first one, use `#main`.
