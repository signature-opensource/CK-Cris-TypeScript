# CK.Cris.AspNet

The HTTP endpoint of Cris (Command Responsibility Segregation): the "/.cris" middleware receives the commands of the
client applications, validates and executes them, and returns their results. It also brings the TypeScript of the
commands, so that each TypeScript client posts them to the endpoint.

## The endpoint

`CrisAspNetService.HandleRequestAsync` reads, validates and executes a command; the `CrisMiddleware` serves "/.cris".
`CrisAspNetHosting` contributes it to the web applications of a host: a host that applies the contributions, like the
"HttpEndpoint" feature of CK.AppIdentity.HttpEndpoint, calls nothing. `CrisApplicationBuilderExtension.EnableCris`
does it on a `WebApplicationBuilder`.

The required "TypeFilterName" query argument names the client that sends the command: the command is read and the
result is written with the filter of the client (`"Client:{Name}"`, see below). A missing one, or one that is not the
filter of a client of the App (like "AllExchangeable"), is a bad request. A route may also accept "AllExchangeable"
(`CrisAspNetService.HandleRequestAsync( ..., acceptAllExchangeable: true )`): the session route "/.cris/auth" of
CK.Cris.AspNet.Authentication does, for the .NET senders (CK.Cris.HttpSender) that are not client applications.

## The frontier of a client

The "Cris" client feature (`CrisClientFeature`) gives a client its frontier: the commands that it sends to "/.cris". Every
client that gets the TypeScript of the commands has one, there is no implicit frontier:

```jsonc
// Illustrative names: the "App" client sends the commands of an assembly, "MiniApp" one command.
"PartyClient": {
  "App":     { "TypeScript": true, "Cris": { "Frontier": { "Types": [ "*, Acme.Front.Commands" ] } } },
  "MiniApp": { "TypeScript": true, "Cris": { "Frontier": { "Types": [ "Acme.Front.IHelloCommand, Acme.Front" ] } } }
}
```

The frontier (`CrisClientConfiguration.Frontier`) is written as the frontiers of the Cris channels, always an object
(`{ "Types": [...], "ExcludedTypes": [...] }`), each entry a name
(`"AllExchangeable"`, `"None"` for the protocol only, or a named frontier of the App), assembly qualified type names and
globs (`"*, Assembly"`) (see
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

The build compiles the frontier of a client into the run time filter `"Client:{Name}"` (`CrisClientFeature.FilterName`)
(the frontier itself is burnt absent: the run time knows the name of the filter of a client):

- a client receives the public commands only: an `[Internal]` command named by the frontier is an error, the other
  ones that a name or a glob brings leave silently, with the types that require them;
- the protocol of "/.cris" (the call result, its error, the ambient values and their collect command) is always there;
- the types that the TypeScript doesn't generate (`FormattedString`, `MCString`, `CodeString`) and the types that
  require them leave.

The compiled set is the exact set of the Poco types of the TypeScript of the client (see
[the Poco types of a client](https://github.com/signature-opensource/CK-TypeScript/blob/stable/CK.TypeScript/README.md#the-poco-types-of-a-client)):
a type that a package or the configuration of the client registers is in the frontier. The clients, their frontier,
their filter and their commands are the "CrisClients" section of the description of the App.

## Routes

A package declares the route of some commands with `[CrisRoute<T>]`, where `T` is a command part: the commands that
extend `T` are posted to this route, and this route accepts only them.

```csharp
// The session commands of CK.Cris.AspNet.Authentication.
[CrisRoute<ICommandAuthenticationSession>( "/.cris/auth" )]
public class CrisAspNetAuthenticationPackage : TypeScriptPackage { }
```

- The route is under "/.cris" (the same-origin check and the cookies of "/.cris" apply to it). "/.cris/net" is
  reserved.
- A command that matches no declared route is posted to "/.cris" (`CrisAspNetService.DefaultRoute`).
- A command that matches two different routes is an error: there is no priority.

The attribute brings the `CrisAspNetService` that serves the route (`[AlsoRegisterType]`): an App that declares a route
has its endpoint. The routes are computed by the engine and generated on the commands (`CrisAspNetService.ICrisRouteImpl`):
`CrisAspNetService.GetRoute` gives the route of a command. The TypeScript generator uses the same routes.

## The TypeScript of the commands

`TypeScriptCrisCommandGenerator` extends the TypeScript of the Poco types in the TypeScript clients that have it in
their type set (see
[the TypeScript clients](https://github.com/signature-opensource/CK-TypeScript/blob/stable/CK.TypeScript/README.md#the-typescript-clients)):

- `CK/Cris/Model.ts`: the `CommandModel` of each command (with its route);
- `AmbientValuesOverride.ts`: the overrides of the ambient values sent with the commands (a sensible one, like the
  actor identifier, is checked by the server);
- `CrisEndpoint.ts` and `HttpCrisEndpoint.ts`: the endpoint that posts each command to its route, with the filter
  of the client (`HttpCrisEndpoint.typeFilterName`).

`CrisAspNetService` and `TypeScriptCrisCommandGenerator` bring each other (`[AlsoRegisterType]`), and the latter brings
the "Cris" client feature (`CrisClientFeatureDriver`): an App that has one has all of them. A client receives only what a client application can
send: an `[Internal]` or `[Private]` command among the types of a client is an error.

The implementation is in CK.Cris.AspNet.Engine.
