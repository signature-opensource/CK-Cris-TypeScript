using CK.Core;
using CK.Cris;
using CK.Setup.Cris;

namespace CK.Setup;

/// <summary>
/// Analyzes the frontier of a client (a <see cref="CrisFrontierConfiguration"/> whose owner is a
/// <see cref="CrisClientConfiguration"/>) after the analyzer of CK.Cris.CKonf (<see cref="CrisFrontierAnalyzer"/>): a
/// client sends the public commands only, an <c>[Internal]</c> command that the frontier names is an error (fix:
/// "RemoveEntry"), as the build finds it (<see cref="CrisClientFrontiers.GetInternalCommands"/>).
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
            report.AddProblem( client.Paths[e],
                               LogLevel.Error,
                               CrisClientFrontiers.InternalCommandMessage( client.Frontier.Path, e ),
                               CKonfReport.RemoveEntryFix );
        }
    }
}
