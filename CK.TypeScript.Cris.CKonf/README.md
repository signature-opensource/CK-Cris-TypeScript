# CK.TypeScript.Cris.CKonf

The configurator's plugin of the frontiers of the TypeScript clients (see
[CK.CKonf.Abstractions](https://github.com/signature-opensource/CK-Engine/blob/stable/CK.CKonf.Abstractions/README.md)): it
completes the analysis of the frontier of a client ([CK.Cris.PartyClient.CKonf](../CK.Cris.PartyClient.CKonf/README.md))
when the client is a TypeScript client of an App that has the TypeScript of the commands
([CK.TypeScript.Cris](../CK.TypeScript.Cris/README.md)).

The TypeScript of a client generates the Poco types of its frontier only: a Poco type that a selected TypeScript package
of the client registers (`[RegisterTypeScriptType<T>]`) must be in it, or the build fails. `TypeScriptCrisCKonfPlugin`
registers `TypeScriptClientFrontierAnalyzer`, that finds them before the build:

- the selection of the TypeScript packages of the client is the build's (`TypeScriptInitializer.SelectClientPackages`:
  the roots of the type set of the client, their closure among its members);
- the type set of the client is the build's (`CrisClientFrontierSection.GetClientSet`, without the types that the
  TypeScript of the commands doesn't generate);
- a registered Poco type outside it is an error on the `"Types"` of the frontier, with the fix "AddEntry" and the type
  itself as its argument (the least widening: the frontier stays what is written, the fix is the user's act);
- a registered Poco type that an entry of the `"ExcludedTypes"` excludes (the type or the glob of its assembly) is an
  error on this entry, with the fix "RemoveEntry" (or the user excludes the package from the client);
- the preview group "Needed by its packages" (`TypeScriptClientFrontierAnalyzer.NeededPreview`) lists them, with the
  same fixes;
- the preview "Commands" becomes the commands of the client without the types that its TypeScript doesn't generate
  (a command that requires a `FormattedString`, an `MCString` or a `CodeString` leaves with it).

What the TypeScript code generators register stays the build's.
