The engine of CK.Cris.AspNet: compiles the frontiers of the clients, generates the routes of the commands and the
TypeScript of the Cris commands and endpoints.

`CrisAspNetServiceEngineAttributeImpl` computes the routes of the commands of each App (from the `[CrisRoute<T>]`
declarations, the same for the client and the server) and generates them on the commands.
`CrisClientsAttributeImpl` compiles the frontier of each client into its run time filter `"Client:{Name}"`
(`CrisClientFrontiers`), `CrisClientAppBuilderContributor` checks the frontiers when the configurator saves.
`TypeScriptCrisCommandGeneratorImpl` generates the TypeScript side in each TypeScript client that has
`TypeScriptCrisCommandGenerator` in its type set, with the Poco types of the frontier of the client:
`CK/Cris/Model.ts`, the `CommandModel` of each command, the `CrisEndpoint` and the `HttpCrisEndpoint`.
