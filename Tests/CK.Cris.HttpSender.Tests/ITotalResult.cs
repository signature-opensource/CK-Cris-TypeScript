namespace CK.Cris.HttpSender.Tests;

public partial interface ITotalResult : IStandardResultPart
{
    int ActorId { get; set; }
    string CultureName { get; set; }
}
