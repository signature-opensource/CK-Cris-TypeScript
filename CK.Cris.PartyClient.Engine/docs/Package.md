The engine of CK.Cris.PartyClient: it compiles the frontier of each client with the types of its App into its run time
filter.

`CrisClientsAttributeImpl` returns the `CrisClientNarrowing` of an App (a technology of the clients excludes the types
that it doesn't handle) and compiles the frontiers once it is closed (`CrisClientFrontiers`).
`CrisClientAppBuilderContributor` checks the frontiers when the configurator saves.

See the [README](https://github.com/signature-opensource/CK-Cris-TypeScript/blob/stable/CK.Cris.PartyClient.Engine/README.md).
