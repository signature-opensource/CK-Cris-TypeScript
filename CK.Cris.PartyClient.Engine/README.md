# CK.Cris.PartyClient.Engine

The engine of the "Cris" client feature ([CK.Cris.PartyClient](../CK.Cris.PartyClient/README.md)): it compiles the
frontier of each client with the types of its App.

## The products of the App

`CrisClientsAttributeImpl` (the engine of `CrisClientFeatureDriver`) works in every App that has the feature:

- `CreateNarrowing` returns the `CrisClientNarrowing` of the App. A technology of the clients takes it and calls
  `CrisClientNarrowing.Exclude( clientName, types )` with the types that it doesn't handle (the TypeScript of the
  commands excludes the types that it doesn't generate).
- `CompileClients` takes its `Closed<CrisClientNarrowing>` (it runs once every contributor has been called) and returns
  the `CrisClientFrontiers` of the App: for each client, its `CrisClientFrontier` (its frontier as written, its filter
  name, its type set and its commands). The type set is the one of the frontier (`CrisFrontierCompiler` of
  [CK.Cris.Engine](https://github.com/signature-opensource/CK-Cris/blob/stable/CK.Cris.Engine/README.md)), plus the
  protocol (`CrisClientFrontiers.ProtocolTypes`), minus the commands that are not public and the narrowing of the
  client. It registers the run time filter `"Client:{Name}"`, burns the frontier absent and describes the clients (the
  "CrisClients" section of the description of the App).

A technology of the clients takes `CrisClientFrontiers` and finds the frontier of its client
(`CrisClientFrontiers.Find`).

The rule of the clients is public, for the configurator's plugin ([CK.Cris.PartyClient.CKonf](../CK.Cris.PartyClient.CKonf/README.md),
that checks a frontier before the build as the build does): `CrisClientFrontiers.GetClientSet` (the type set of a client
from its compiled frontier and its narrowing), `CrisClientFrontiers.GetInternalCommands` (the `[Internal]` commands that
a frontier names) and `InternalCommandMessage` (their error).

## The check of the configuration

`CrisClientAppBuilderContributor` checks the frontiers of the clients when the App builder reads the "ckonf.jsonc" (so
the errors show when the configurator saves): a client that has the "Cris" feature has a valid `"Frontier"` whose names
are "AllExchangeable", "None" or named frontiers of the App. The types are checked by the engine: they need the Poco
type system of the App.
