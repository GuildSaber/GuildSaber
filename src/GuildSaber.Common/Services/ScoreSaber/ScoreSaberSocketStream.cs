using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using CSharpFunctionalExtensions;
using GuildSaber.Common.Services.ScoreSaber.Models.Responses;
using Error = GuildSaber.Common.Services.ScoreSaber.Errors.ClientWebSocketStreamError;
using static GuildSaber.Common.Services.ScoreSaber.Errors.ClientWebSocketStreamError;

namespace GuildSaber.Common.Services.ScoreSaber;

/// <summary>
/// Provides a WebSocket stream for receiving real-time score updates from the ScoreSaber API.
/// This class establishes a connection to the ScoreSaber socket and yields parsed scores
/// as they are received.
/// </summary>
/// <param name="baseUri">The base URI of the ScoreSaber WebSocket endpoint.</param>
/// <remarks>
/// The stream automatically handles WebSocket connection management, message buffering, and
/// deserialization of incoming JSON messages. It includes both personal bests and other plays.
/// The class implements both <see cref="IDisposable" /> and <see cref="IAsyncDisposable" /> for
/// proper resource cleanup and can only be enumerated once at a time.
/// </remarks>
public sealed class ScoreSaberSocketStream(Uri baseUri) : IAsyncEnumerable<Result<ScoreSocketMessage, Error>>,
    IDisposable,
    IAsyncDisposable
{
    private const int FrameLength = 1024;
    private const int MaxMessageLength = 5 * 1024 * 1024;

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowOutOfOrderMetadataProperties = true,
        RespectNullableAnnotations = true
    };

    private readonly byte[] _receiveBuffer = new byte[MaxMessageLength];

    private readonly Uri _socketUri = new(baseUri, "ws");
    private int _receiveBufferWPos;
    private ClientWebSocket? _webSocket;

    internal WebSocketState State => _webSocket?.State ?? WebSocketState.None;

    /// <summary>
    /// Asynchronously disposes of the WebSocket connection and associated resources.
    /// </summary>
    /// <returns>A <see cref="ValueTask" /> representing the asynchronous disposal operation.</returns>
    public async ValueTask DisposeAsync() => await CleanupWebSocketAsync();

    /// <summary>
    /// Returns an asynchronous enumerator that iterates through the WebSocket messages.
    /// </summary>
    /// <param name="cancellationToken">A cancellation token to cancel the enumeration.</param>
    /// <returns>
    /// An async enumerator that yields <see cref="Result{T, TError}" /> containing either:
    /// - Success with a <see cref="ScoreSocketMessage" /> for valid messages
    /// - Failure with an <see cref="Error" /> for connection issues, deserialization failures, or protocol errors
    /// </returns>
    /// <exception cref="InvalidOperationException">Thrown when the stream is already being enumerated.</exception>
    /// <remarks>
    /// The enumerator will:
    /// <list type="bullet">
    ///     <item>Establish a WebSocket connection to the ScoreSaber endpoint</item>
    ///     <item>Continuously receive and parse score messages until cancellation or connection loss</item>
    ///     <item>Yield a deserialization error for a malformed message and continue with the next message</item>
    ///     <item>Automatically handle connection cleanup on completion or error</item>
    ///     <item>Stop enumeration on cancellation, connection errors, or non-text WebSocket messages</item>
    /// </list>
    /// The stream skips the initial greeting and only yields commands named "score".
    /// A message that fills the 5 MiB buffer before its final fragment yields a <see cref="Error.MessageTooLong" /> error.
    /// </remarks>
    public async IAsyncEnumerator<Result<ScoreSocketMessage, Error>> GetAsyncEnumerator(
        CancellationToken cancellationToken = default)
    {
        if (StreamAlreadyInUse())
            throw new InvalidOperationException("Stream is already in use.");

        _webSocket = new ClientWebSocket();
        _receiveBufferWPos = 0;

        var connectResult = await TryConnectWebSocket(_webSocket, _socketUri, cancellationToken);

        try
        {
            if (connectResult.TryGetError(out var connectionException))
            {
                if (connectionException is not OperationCanceledException)
                    yield return Failure<ScoreSocketMessage, Error>(new ConnectionError(connectionException));

                yield break;
            }

            while (!cancellationToken.IsCancellationRequested)
            {
                if (_webSocket.State != WebSocketState.Open)
                {
                    yield return Failure<ScoreSocketMessage, Error>(
                        new ConnectionLost(_webSocket.State));

                    yield break;
                }

                var idealSize = Math.Min(FrameLength, _receiveBuffer.Length - _receiveBufferWPos);
                var receiveArraySegment = new ArraySegment<byte>(_receiveBuffer, _receiveBufferWPos, idealSize);

                if (!(await TryReceiveAsync(_webSocket, receiveArraySegment, cancellationToken).ConfigureAwait(false))
                    .TryGetValue(out var received, out var receiveException))
                {
                    if (receiveException is not OperationCanceledException)
                        yield return Failure<ScoreSocketMessage, Error>(new ConnectionError(receiveException));

                    yield break;
                }

                if (received.MessageType is not WebSocketMessageType.Text)
                {
                    yield return Failure<ScoreSocketMessage, Error>(
                        new UnknownMessageType($"Received unsupported message type: {received.MessageType}"));

                    yield break;
                }

                if (!TryIncrementByChecked(ref _receiveBufferWPos, received.Count)
                    || _receiveBufferWPos == MaxMessageLength && !received.EndOfMessage)
                {
                    yield return Failure<ScoreSocketMessage, Error>(
                        new MessageTooLong("Received message exceeds maximum length of 5 MB"));

                    yield break;
                }

                // If the message is not complete, continue receiving
                if (!received.EndOfMessage) continue;

                // Message should already be in UTF-8 format in this case, no need for encoding conversion
                var mem = _receiveBuffer.AsMemory(0, _receiveBufferWPos);

                _receiveBufferWPos = 0;

                // ScoreSaber sends a plain text greeting before the first JSON message.
                if (mem.Span.SequenceEqual("Connected to the ScoreSaber WSS"u8)) continue;

                if (!TryDeserializeMessage<SocketCommand>(mem.Span, _jsonOptions)
                        .TryGetValue(out var command, out var error))
                {
                    yield return Failure<ScoreSocketMessage, Error>(error);
                    continue;
                }

                if (command is ScoreCommand(var score)) yield return score;
            }
        }
        finally
        {
            await CleanupWebSocketAsync();
        }
    }

    /// <summary>
    /// Releases all resources used by the <see cref="ScoreSaberSocketStream" />.
    /// </summary>
    /// <remarks>
    /// This method disposes the WebSocket connection synchronously and resets internal state.
    /// For asynchronous disposal with proper connection closure, use <see cref="DisposeAsync" />.
    /// </remarks>
    public void Dispose()
    {
        _webSocket?.Dispose();
        _webSocket = null;
    }

    #region Private Helper Methods

    /// <summary>
    /// Safely attempts to receive data from the WebSocket with exception handling.
    /// </summary>
    /// <param name="webSocket">The WebSocket to receive from.</param>
    /// <param name="buffer">The buffer to store received data.</param>
    /// <param name="cancellationToken">A cancellation token for the receive operation.</param>
    /// <returns>
    /// A result containing either the <see cref="WebSocketReceiveResult" /> on success,
    /// or the <see cref="Exception" /> that occurred during the receive operation.
    /// </returns>
    private static async ValueTask<Result<WebSocketReceiveResult, Exception>> TryReceiveAsync(
        ClientWebSocket webSocket, ArraySegment<byte> buffer, CancellationToken cancellationToken)
    {
        try
        {
            return Success<WebSocketReceiveResult, Exception>(await webSocket.ReceiveAsync(buffer, cancellationToken)
                .ConfigureAwait(false));
        }
        catch (Exception ex)
        {
            return Failure<WebSocketReceiveResult, Exception>(ex);
        }
    }

    private static bool TryIncrementByChecked(ref int value, int increment)
    {
        try
        {
            checked
            {
                value += increment;
            }

            return true;
        }
        catch (OverflowException)
        {
            return false;
        }
    }

    private static Result<T, DeserializationError> TryDeserializeMessage<T>(
        ReadOnlySpan<byte> utf8Json,
        JsonSerializerOptions? options = null)
    {
        try
        {
            var message = JsonSerializer.Deserialize<T>(utf8Json, options);

            if (message is null)
                return Failure<T, DeserializationError>(new DeserializationError(
                    new JsonException("Deserialized message is null"), Encoding.UTF8.GetString(utf8Json)));

            return message;
        }
        catch (JsonException ex)
        {
            return Failure<T, DeserializationError>(
                new DeserializationError(ex, Encoding.UTF8.GetString(utf8Json)));
        }
    }

    private static async ValueTask<UnitResult<Exception>> TryConnectWebSocket(
        ClientWebSocket clientWebSocket, Uri uri, CancellationToken cancellationToken)
    {
        try
        {
            await clientWebSocket.ConnectAsync(uri, cancellationToken);

            return UnitResult.Success<Exception>();
        }
        catch (Exception ex)
        {
            return Failure(ex);
        }
    }

    private async Task CleanupWebSocketAsync()
    {
        if (_webSocket is { State: WebSocketState.Open or WebSocketState.CloseReceived })
        {
            using var closeTimeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(2));

            try
            {
                await _webSocket.CloseAsync(
                    WebSocketCloseStatus.NormalClosure,
                    "Closing connection",
                    closeTimeoutCts.Token);
            }
            catch
            {
                // Ignore exceptions during cleanup
            }
        }

        _webSocket?.Dispose();
        _webSocket = null;
    }

    private bool StreamAlreadyInUse() => _webSocket is not null;

    #endregion
}