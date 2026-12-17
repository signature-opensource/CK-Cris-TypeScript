The engine of CK.Cris.AspNet: generates the routes of the commands and the TypeScript of the Cris commands and
endpoints.

`CrisAspNetServiceEngineAttributeImpl` computes the routes of the commands of each App (from the `[CrisRoute<T>]`
declarations, the same for the client and the server) and generates them on the commands.
`TypeScriptCrisCommandGeneratorImpl` generates the TypeScript side in each TypeScript client that has
`TypeScriptCrisCommandGenerator` in its type set: `CK/Cris/Model.ts`, the `CommandModel` of each command, the
`CrisEndpoint` and the `HttpCrisEndpoint`.
