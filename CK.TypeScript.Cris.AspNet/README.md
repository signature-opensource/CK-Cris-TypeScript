# CK.TypeScript.Cris.AspNet

The TypeScript of the Cris commands over HTTP: the `HttpCrisEndpoint` that posts the commands of a TypeScript client to
the "/.cris" endpoint of its party ([CK.Cris.AspNet](../CK.Cris.AspNet/README.md)), each one to its route, with the
filter of the client.

`HttpCrisEndpointGenerator` is a type of the App: it brings the TypeScript of the commands
(`TypeScriptCrisCommandGenerator` of [CK.TypeScript.Cris](../CK.TypeScript.Cris/README.md)) and the endpoint
(`CrisAspNetService`). In every TypeScript client of the App, its engine (CK.TypeScript.Cris.AspNet.Engine) extends the
generated code:

- the `CommandModel` of a command that has a declared route (`[CrisRoute<T>]`) overrides its `route` (the routes of
  the server: the client and the server always agree);
- `CK/Cris/HttpCrisEndpoint.ts`: the `HttpCrisEndpoint`, that extends the `CrisEndpoint`. It posts a command to the url
  of its route (`HttpCrisEndpoint.getCommandUrl`) with the filter of the client (`HttpCrisEndpoint.typeFilterName`, the
  "TypeFilterName" query argument). Its hooks (`HttpCrisEndpoint.addHook`, `HttpCrisEndpointHook`) add headers to the
  sent commands and see the executed ones (the authentication uses them). It requires the JSON serialization of the
  Poco types and axios (a peer dependency).

```ts
const ep = new HttpCrisEndpoint( axios );   // Posts to window.location.origin + '/.cris'.
const r = await ep.sendOrThrowAsync( new HelloCommand( "World" ) );
```

An Angular application gets it from CK.Ng.Cris.AspNet.
