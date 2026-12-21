using System.Security.Cryptography;
using System.Text;

namespace LearnLock.Core;

/// <summary>
/// The parent PIN is stored as PBKDF2-SHA256 (salt, iterations, 32-byte hash, base64), the same scheme
/// Set-LearnLockPin.ps1 writes with .NET Framework's Rfc2898DeriveBytes, so either side can create it.
/// </summary>
public static class PinHasher
{
	public const int DefaultIterations = 200_000;
	public const int MinLength = 4;
	public const int MaxLength = 8;
	private const int HashBytes = 32;
	private const int SaltBytes = 16;

	public static bool IsValidFormat(string? pin) =>
		pin is not null && pin.Length is >= MinLength and <= MaxLength && pin.All(c => c is >= '0' and <= '9');

	public static PinHash Create(string pin, int iterations = DefaultIterations, byte[]? salt = null)
	{
		if (!IsValidFormat(pin))
		{
			throw new ArgumentException($"The PIN must be {MinLength} to {MaxLength} digits.", nameof(pin));
		}

		salt ??= RandomNumberGenerator.GetBytes(SaltBytes);
		byte[] hash = Derive(pin, salt, iterations);
		return new PinHash { Salt = Convert.ToBase64String(salt), Hash = Convert.ToBase64String(hash), Iterations = iterations };
	}

	public static bool Verify(string? pin, PinHash? stored)
	{
		if (stored is null || !IsValidFormat(pin) || stored.Iterations <= 0)
		{
			return false;
		}

		try
		{
			byte[] salt = Convert.FromBase64String(stored.Salt);
			byte[] expected = Convert.FromBase64String(stored.Hash);
			if (salt.Length == 0 || expected.Length != HashBytes)
			{
				return false;
			}

			return CryptographicOperations.FixedTimeEquals(Derive(pin!, salt, stored.Iterations), expected);
		}
		catch (FormatException)
		{
			return false;
		}
	}

	public static bool IsConfigured(PinHash? stored) =>
		stored is not null && stored.Iterations > 0 && !string.IsNullOrEmpty(stored.Salt) && !string.IsNullOrEmpty(stored.Hash);

	private static byte[] Derive(string pin, byte[] salt, int iterations) =>
		Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(pin), salt, iterations, HashAlgorithmName.SHA256, HashBytes);
}

/// <summary>Slows down guessing: after 3 wrong PINs the child waits 30 s, doubling up to 5 minutes.</summary>
public sealed class PinGuard
{
	private const int FreeAttempts = 3;
	private static readonly TimeSpan FirstWait = TimeSpan.FromSeconds(30);
	private static readonly TimeSpan MaxWait = TimeSpan.FromMinutes(5);

	private readonly Func<DateTime> _clock;
	private int _failures;
	private DateTime _lockedUntil = DateTime.MinValue;

	public PinGuard(Func<DateTime> clock) => _clock = clock;

	/// <summary>Seconds left before another try is allowed; 0 when a try is allowed now.</summary>
	public int SecondsToWait()
	{
		TimeSpan left = _lockedUntil - _clock();
		return left > TimeSpan.Zero ? (int)Math.Ceiling(left.TotalSeconds) : 0;
	}

	public void RecordFailure()
	{
		_failures++;
		if (_failures >= FreeAttempts)
		{
			int doublings = Math.Min(_failures - FreeAttempts, 10);
			TimeSpan wait = TimeSpan.FromTicks(Math.Min(FirstWait.Ticks << doublings, MaxWait.Ticks));
			_lockedUntil = _clock() + wait;
		}
	}

	public void RecordSuccess()
	{
		_failures = 0;
		_lockedUntil = DateTime.MinValue;
	}
}
