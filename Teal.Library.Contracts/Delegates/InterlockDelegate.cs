namespace Teal.Library.Contracts
{
    /// <summary>
    /// A check that runs before a move. Return CanProceed = false, with the reasons in
    /// Failures, to block the move.
    /// </summary>
    public delegate InterlockResult InterlockDelegate();
}
