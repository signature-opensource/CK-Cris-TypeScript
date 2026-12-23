# CK.TypeScript.Cris.Engine

The engine of [CK.TypeScript.Cris](../CK.TypeScript.Cris/README.md): the TypeScript of the Cris commands in the
TypeScript clients of an App, on the frontiers of the clients
([CK.Cris.PartyClient.Engine](../CK.Cris.PartyClient.Engine/README.md)).

`TypeScriptCrisCommandGeneratorImpl`:

- in the App, `NarrowClients` excludes the types that the TypeScript doesn't generate
  (`TypeScriptInitializer.NotGeneratedTypes`) from the frontier of each TypeScript client (`CrisClientNarrowing`);
- in each TypeScript client, `AddCrisGenerator` restricts the Poco types of the client to its frontier
  (`TypeScriptInitializer.RestrictPocoTypes`), adds the code generator and returns the `TypeScriptCrisCode` of the
  client.

## Extending the TypeScript of the commands

`TypeScriptCrisCode` is a product of the TypeScript client: a transport of the commands subscribes to its events.

- `TypeScriptCrisCode.CommandModelGenerating` is raised for each command when its `CommandModel` class is generated:
  `CrisCommandModelEventArgs.Members` is the first part of its body (the HTTP transport writes the route of the
  command there).
- `TypeScriptCrisCode.EndpointGenerated` is raised once `CrisEndpoint.ts` is generated:
  `CrisEndpointGeneratedEventArgs` gives the TypeScript context, the "CK/Cris/Model.ts" file and the abstract
  `CrisEndpoint` that the endpoint of the transport extends.
- `TypeScriptCrisCode.Frontier` is the compiled frontier of the client: its `FilterName` is the run time filter that the
  transport sends.

The engine action of a transport takes the `TypeScriptCrisCode` with the `TypeScriptInitializer` of the client: it is
called before the TypeScript context is created, so its handlers are there when the code is generated.

```csharp
[ReaDI]
public void AddHttpEndpoint( TypeScriptGenContext target, TypeScriptInitializer initializer, TypeScriptCrisCode code, CrisRoutes routes )
```
