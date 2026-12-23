# CK.TypeScript.Cris

The TypeScript of the Cris commands: it extends the TypeScript of the Poco types in the TypeScript clients of an App,
so that a client application builds, checks and sends its commands. It is a technology of the clients: it generates no
transport, a transport adds its own endpoint (the HTTP one is
[CK.TypeScript.Cris.AspNet](../CK.TypeScript.Cris.AspNet/README.md)).

## The trigger

`TypeScriptCrisCommandGenerator` is a type of the App, not a package: when the App has it, every TypeScript client of
the App (see
[the TypeScript clients](https://github.com/signature-opensource/CK-TypeScript/blob/stable/CK.TypeScript/README.md#the-typescript-clients))
gets the TypeScript of the commands. It brings the "Cris" client feature (`CrisClientFeatureDriver` of
[CK.Cris.PartyClient](../CK.Cris.PartyClient/README.md)): each of these clients has a frontier, an error otherwise.

## The Poco types of a client

The frontier of the client is the exact set of the Poco types of its TypeScript (see
[the Poco types of a client](https://github.com/signature-opensource/CK-TypeScript/blob/stable/CK.TypeScript/README.md#the-poco-types-of-a-client)):
a type that a package or the configuration of the client registers is in the frontier. The types that the TypeScript
doesn't generate (`FormattedString`, `MCString`, `CodeString`) leave the frontiers of the TypeScript clients, with the
types that require them. A client receives only what a client application can send: an `[Internal]` or `[Private]`
command among the TypeScript types of a client is an error.

## The generated code

- `CK/Cris/Model.ts`: `ICommand`, `ExecutedCommand`, `CrisError` and the `CommandModel` of each command;
- `AmbientValuesOverride.ts`: the overrides of the ambient values sent with the commands (a sensible one, like the
  actor identifier, is checked by the server);
- `CK/Cris/CrisEndpoint.ts`: the abstract `CrisEndpoint` that applies the ambient values and sends a command with its
  `doSendAsync`, implemented by the endpoint of a transport.

The implementation is in [CK.TypeScript.Cris.Engine](../CK.TypeScript.Cris.Engine/README.md).
