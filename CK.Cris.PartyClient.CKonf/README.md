# CK.Cris.PartyClient.CKonf

The configurator's plugin of the frontiers of the clients (see
[CK.CKonf.Abstractions](https://github.com/signature-opensource/CK-Engine/blob/stable/CK.CKonf.Abstractions/README.md)): it
completes the analysis of a frontier by [CK.Cris.CKonf](https://github.com/signature-opensource/CK-Cris/blob/stable/CK.Cris.CKonf/README.md)
when the frontier is the one of a client, with the rule of the clients of
[CK.Cris.PartyClient.Engine](../CK.Cris.PartyClient.Engine/README.md) at the version of the edited solution.

`CrisPartyClientCKonfPlugin` registers `CrisClientFrontierAnalyzer` for the frontier model (`CrisFrontierConfiguration`).
It runs after the analyzer of CK.Cris.CKonf (the analyzers run in the dependency order of their assemblies) and analyzes
the frontiers whose owner is the "Cris" feature of a client (`CrisClientConfiguration`):

- an `[Internal]` command that the frontier names is refused (its entry's state, `CKonfReport.SetEntryState`) with an
  error on its entry, with the fix "RemoveEntry": a client sends
  the public commands only (the ones that a name or a glob brings leave silently, as in the build);
- the preview "Commands" of CK.Cris.CKonf is replaced by the commands of the type set of the client: its public commands,
  with the collect command of the protocol (`CKonfReport.RemovePreviews`, `CrisFrontierAnalyzer.AddCommandsPreview`);
- the preview "All types" is replaced the same way by all the types of this set. The ones that every client has, even
  with an empty frontier, are marked "(protocol)": the call result, the ambient values and what they bring.

## The frontier of a client, for the technologies of the clients

`CrisClientFrontierSection.TryCreate( monitor, section )` reads and compiles the frontier of a client as the build does,
for the analyzers of the technologies of the clients (the TypeScript of the commands is one): the name of the client and
its section (its features), the frontier and the path of each entry, the compiler of the App and the compiled frontier.
`GetClientSet( narrowing )` is the type set of the client (`CrisClientFrontiers.GetClientSet`: the public commands, the
protocol, without the types that a technology doesn't handle). It is null when the section is not the frontier of a client,
or when it is invalid: its problems are the ones of the analyzer of CK.Cris.CKonf.
