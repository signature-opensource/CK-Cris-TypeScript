using CK.AppIdentity;
using CK.Core;

namespace CK.Cris.AspNet;

/// <summary>
/// The "Cris" client feature: the frontier of the client, what it can send to "/.cris" and receive from it (its
/// <see cref="CrisClientConfiguration.Frontier"/>). Every client that gets the TypeScript of the Cris commands has one:
/// there is no implicit frontier.
/// <para>
/// The build compiles the frontier into the run time filter "Client:{Name}" (<see cref="FilterName"/>): "/.cris" reads and
/// writes a request with the filter of a client that it names, never with another one (see <see cref="CrisAspNetService"/>).
/// </para>
/// </summary>
[PartyClientFeature( "Cris" )]
public sealed class CrisClientFeature : ClientFeature
{
    /// <summary>
    /// The prefix of the name of the run time filter of a client: "Client:".
    /// </summary>
    public const string FilterPrefix = "Client:";

    /// <summary>
    /// Initializes a new feature.
    /// </summary>
    /// <param name="client">The client.</param>
    /// <param name="model">The configuration model.</param>
    public CrisClientFeature( PartyClient client, CrisClientConfiguration model )
        : base( client )
    {
    }

    /// <summary>
    /// Gets the name of the run time filter of the client: its frontier, compiled by the build ("Client:{Name}").
    /// </summary>
    public string FilterName => FilterPrefix + Client.Name;
}

/// <summary>
/// The configuration model of the "Cris" client feature.
/// </summary>
public sealed class CrisClientConfiguration : IConfigurationModel
{
    /// <summary>
    /// Gets the frontier of the client: the commands that it can send to "/.cris", and the types that come with them. It is
    /// a <see cref="CrisFrontierConfiguration"/>, <c>{ "Types": [...], "ExcludedTypes": [...] }</c>: the union of its "Types"
    /// minus its "ExcludedTypes", each entry:
    /// <list type="bullet">
    ///   <item>an entry without a comma is a name: <c>"AllExchangeable"</c> (every public command), <c>"None"</c> (no
    ///   command: the protocol only), or a named frontier of the App (the <c>"Frontiers"</c> of the "Cris" singleton, see
    ///   <see cref="CrisConfiguration"/>);</item>
    ///   <item>an assembly qualified type name is a Poco type, with its closure (<c>"Acme.ICreateOrderCommand, Acme"</c>):
    ///   an <c>[Internal]</c> or <c>[Private]</c> command is an error;</item>
    ///   <item><c>"*, Assembly"</c> is the Poco types of an assembly;</item>
    ///   <item>the <c>"ExcludedTypes"</c> win.</item>
    /// </list>
    /// A client receives the public commands only: the other ones that a name or a glob brings leave, with the types that
    /// require them. The protocol of "/.cris" (the call result, its error, the ambient values and their collect command) is
    /// never written: it is always there.
    /// <para>
    /// This is a Compile value: the build compiles it into the run time filter of the client ("Client:{Name}",
    /// <see cref="CrisClientFeature.FilterName"/>) and burns it absent: the run time knows the name of the filter.
    /// </para>
    /// </summary>
    [Compile]
    public CrisFrontierConfiguration? Frontier { get; init; }
}

/// <summary>
/// Creates the "Cris" feature of the clients that declare it. Its engine (<see cref="CrisClientsAttribute"/>) compiles the
/// frontiers of the clients.
/// </summary>
[CrisClients]
public sealed class CrisClientFeatureDriver : ClientFeatureDriver<CrisClientFeature, CrisClientConfiguration>
{
    /// <inheritdoc />
    protected override CrisClientFeature? Create( IActivityMonitor monitor, PartyClient client, CrisClientConfiguration model )
    {
        return new CrisClientFeature( client, model );
    }
}

/// <summary>
/// The engine of the Cris clients (CK.Cris.AspNet.Engine): it compiles the frontier of each client into its run time
/// filter, burns its name, gives it to the TypeScript of the client (its Poco types) and describes it.
/// </summary>
[System.AttributeUsage( System.AttributeTargets.Class, AllowMultiple = false, Inherited = false )]
public sealed class CrisClientsAttribute : EngineAttribute
{
    /// <summary>
    /// Initializes a new <see cref="CrisClientsAttribute"/>.
    /// </summary>
    public CrisClientsAttribute()
        : base( "CK.Setup.CrisClientsAttributeImpl, CK.Cris.AspNet.Engine" )
    {
    }
}
