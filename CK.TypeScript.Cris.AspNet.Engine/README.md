# CK.TypeScript.Cris.AspNet.Engine

The engine of [CK.TypeScript.Cris.AspNet](../CK.TypeScript.Cris.AspNet/README.md).

`HttpCrisEndpointGeneratorImpl.AddHttpEndpoint` is called in each TypeScript client of an App that has the
`HttpCrisEndpointGenerator`. It takes the TypeScript of the commands of the client (`TypeScriptCrisCode`, see
[CK.TypeScript.Cris.Engine](../CK.TypeScript.Cris.Engine/README.md#extending-the-typescript-of-the-commands)) and the
routes of the commands (`CrisRoutes`, computed by CK.Cris.AspNet.Engine from the `[CrisRoute<T>]` declarations):

- on `TypeScriptCrisCode.CommandModelGenerating`, it writes the route of a command that has a declared one;
- on `TypeScriptCrisCode.EndpointGenerated`, it generates `HttpCrisEndpoint.ts` with the filter name of the client
  (`CrisClientFrontier.FilterName`), when the JSON serialization is there (the endpoint uses its `CTSType`).
