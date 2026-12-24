using CK.Core;
using CK.Cris;
using CK.Setup.Cris;

namespace CK.Setup;

/// <summary>
/// Analyzes the frontier of a client (a <see cref="CrisFrontierConfiguration"/> whose owner is a
/// <see cref="CrisClientConfiguration"/>) after the analyzer of CK.Cris.CKonf (<see cref="CrisFrontierAnalyzer"/>): a
/// client sends the public commands only, an <c>[Internal]</c> command that the frontier names is refused
/// (<see cref="CKonfEntryState.Refused"/>) with an error (fix: "RemoveEntry"), as the build finds it (<see cref="CrisClientFrontiers.GetInternalCommands"/>). The preview "Commands"
/// (<see cref="CrisFrontierAnalyzer.CommandsPreview"/>) becomes the commands of the type set of the client
/// (<see cref="CrisClientFrontierSection.GetClientSet"/>): its public commands, with the protocol. The preview "All types"
/// (<see cref="CrisFrontierAnalyzer.TypesPreview"/>) becomes the types of this set: the ones that every client has (the
/// protocol) are marked.
/// </summary>
public sealed class CrisClientFrontierAnalyzer : ICKonfSectionAnalyzer
{
    /// <inheritdoc />
    public void Analyze( IActivityMonitor monitor, CKonfSection section, CKonfReport report )
    {
        var client = CrisClientFrontierSection.TryCreate( monitor, section );
        if( client == null ) return;
        foreach( var e in CrisClientFrontiers.GetInternalCommands( client.Compiler, client.Frontier ) )
        {
            // The entry is a known command (CK.Cris.CKonf), refused in the frontier of a client.
            report.SetEntryState( client.Paths[e], CKonfEntryState.Refused );
            report.AddProblem( client.Paths[e],
                               LogLevel.Error,
                               CrisClientFrontiers.InternalCommandMessage( client.Frontier.Path, e ),
                               CKonfReport.RemoveEntryFix );
        }
        // The commands that the client sends: its public ones only (with the collect command of the protocol).
        report.RemovePreviews( CrisFrontierAnalyzer.CommandsPreview );
        var set = client.GetClientSet( [] );
        CrisFrontierAnalyzer.AddCommandsPreview( report, set );
        // The protocol is what a client with an empty frontier has.
        report.RemovePreviews( CrisFrontierAnalyzer.TypesPreview );
        var protocol = CrisClientFrontiers.GetClientSet( set.TypeSystem.SetManager.EmptyExchangeable, [] );
        CrisFrontierAnalyzer.AddTypesPreview( report, set, protocol );
    }
}
