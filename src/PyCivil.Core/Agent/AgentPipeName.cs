using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace PyCivil.Core.Agent;

/// <summary>
/// Builds and validates the Windows named pipe name of a Civil 3D agent host,
/// shared by <c>PyCivil.Civil3D</c> and <c>PyCivil.CLI</c>.
/// </summary>
public static class AgentPipeName
{
    private const string Prefix = "pycivil-agent-";
    private const int NonceBytes = 16;
    private const string ProcessIdDigits = "[0-9]{1,10}";

    private static readonly Regex CurrentPattern = new(
        "^" + Prefix + ProcessIdDigits + "-[0-9a-f]{" + (NonceBytes * 2) + @"}\z",
        RegexOptions.Compiled);

    /// <summary>
    /// Creates a new pipe name for the given host process id with a fresh 32-hex-character random nonce.
    /// </summary>
    /// <param name="processId">Host Civil 3D process id.</param>
    public static string Create(int processId)
    {
        byte[] nonce = RandomNumberGenerator.GetBytes(NonceBytes);
        return Prefix + processId + "-" + Convert.ToHexString(nonce).ToLowerInvariant();
    }

    /// <summary>
    /// Returns <see langword="true"/> when <paramref name="name"/> matches the strict
    /// <c>pycivil-agent-&lt;pid&gt;-&lt;32hex&gt;</c> format.
    /// </summary>
    /// <param name="name">Candidate pipe name.</param>
    public static bool IsValid(string? name) =>
        name is not null && CurrentPattern.IsMatch(name);
}
