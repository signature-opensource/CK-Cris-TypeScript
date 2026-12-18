using CK.Core;

#pragma warning disable CS1591 // Missing XML comment for publicly visible type or member

namespace CK.Cris.Tests;

public partial interface IResult : IPoco
{
    int Val { get; set; }
}

/// <summary>
/// Extends the basic result with a <see cref="MoreVal"/>.
/// </summary>
public partial interface IMoreResult : IResult
{
    /// <summary>
    /// Gets or sets the More value.
    /// </summary>
    int MoreVal { get; set; }
}

public partial interface IAnotherResult : IResult
{
    int AnotherVal { get; set; }
}

public partial interface IUnifiedResult : IMoreResult, IAnotherResult { }

public partial interface IWithPocoResultCommand : ICommand<IResult> { }

public partial interface IWithMorePocoResultCommand : IWithPocoResultCommand, ICommand<IMoreResult> { }

public partial interface IWithAnotherPocoResultCommand : IWithPocoResultCommand, ICommand<IAnotherResult> { }

public partial interface IWithTheResultUnifiedCommand : IWithMorePocoResultCommand, IWithAnotherPocoResultCommand, ICommand<IUnifiedResult> { }


// Cannot work: the results are NOT unified in a final type.
public partial interface IUnifiedButNotTheResultCommand : IWithMorePocoResultCommand, IWithAnotherPocoResultCommand { }
