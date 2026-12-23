# CK.Cris.PartyClient

The "Cris" client feature: the frontier of a client, the Cris commands that it sends to its party and the types that
come with them. It is neutral: neither a transport (the HTTP endpoint of CK.Cris.AspNet is one) nor a technology of the
client (the TypeScript of CK.TypeScript.Cris is one) is here. A client that sends commands has a frontier, there is no
implicit one.

## The frontier of a client

The "Cris" client feature (`CrisClientFeature`, created by `CrisClientFeatureDriver`) gives a client its frontier
(see [the client features](https://github.com/signature-opensource/CK-AppIdentity/blob/stable/CK.AppIdentity.PartyClient/README.md)):

```jsonc
// Illustrative names: the "App" client sends the commands of an assembly, "MiniApp" one command.
"PartyClient": {
  "App":     { "TypeScript": true, "Cris": { "Frontier": { "Types": [ "*, Acme.Front.Commands" ] } } },
  "MiniApp": { "TypeScript": true, "Cris": { "Frontier": { "Types": [ "Acme.Front.IHelloCommand, Acme.Front" ] } } }
}
```

The frontier (`CrisClientConfiguration.Frontier`) is written as the frontiers of the Cris channels, always an object
(`{ "Types": [...], "ExcludedTypes": [...] }`), each entry a name (`"AllExchangeable"`, `"None"` for the protocol only,
or a named frontier of the App), assembly qualified type names and globs (`"*, Assembly"`) (see
[the frontiers](https://github.com/signature-opensource/CK-Cris/blob/stable/CK.Cris.Engine/README.md#the-frontiers-are-parsed-here-checked-twice-and-compiled-with-the-types-of-each-app)).

A frontier written once and extended elsewhere is a named frontier of the App: a deployment that adds a package whose
client sends more commands writes the name with them (the overlay of a deployment replaces an array, it doesn't merge
it):

```jsonc
// The central configuration: the named frontier "Editor", the client's frontier names it.
"Cris": { "Frontiers": { "Editor": { "Types": [ "*, Acme.Editor", "*, Acme.Files" ] } } },
// ... "PartyClient": { "App": { "Cris": { "Frontier": { "Types": [ "Editor" ] } } } }

// The overlay of a deployment that adds a desktop host: the same frontier and its commands.
// ... "PartyClient": { "App": { "Cris": { "Frontier": { "Types": [ "Editor", "*, Acme.Desktop" ] } } } }
```

## The compiled frontier

The build compiles the frontier of a client into the run time filter `"Client:{Name}"` (`CrisClientFeature.FilterName`)
(the frontier itself is burnt absent: the run time knows the name of the filter of a client):

- a client receives the public commands only: an `[Internal]` command named by the frontier is an error, the other
  ones that a name or a glob brings leave silently, with the types that require them;
- the protocol of a client (the call result, its error, the ambient values and their collect command, the level of a
  user message) is always there;
- the types that a technology of the client doesn't handle leave, with the types that require them (the TypeScript of
  the commands removes `FormattedString`, `MCString` and `CodeString`).

A transport of the commands reads and writes a request of a client with the filter of this client. The clients, their
frontier, their filter and their commands are the "CrisClients" section of the description of the App.

The implementation is in [CK.Cris.PartyClient.Engine](../CK.Cris.PartyClient.Engine/README.md).

The configurator checks the frontier of a client as the build does (an `[Internal]` command that it names): see its
plugin [CK.Cris.PartyClient.CKonf](../CK.Cris.PartyClient.CKonf/README.md).
