using DynamoServices;
using System;
using System.Collections.Generic;
using Xunit;

namespace DynamoNTS.Tests.Helpers
{
    /// <summary>
    /// Serializes test classes that subscribe to the global Dynamo warning event so parallel runs do not mix messages.
    /// </summary>
    [CollectionDefinition("WarningCapture", DisableParallelization = true)]
    public sealed class WarningCaptureCollection
    {
    }

    /// <summary>
    /// Captures the node warnings raised through the Dynamo warning channel so tests can assert them.
    /// </summary>
    internal sealed class WarningCapture : IDisposable
    {
        private readonly List<string> _messages = new List<string>();

        internal WarningCapture()
        {
            LogWarningMessageEvents.LogWarningMessage += OnWarning;
        }

        internal IReadOnlyList<string> Messages => _messages;

        public void Dispose()
        {
            LogWarningMessageEvents.LogWarningMessage -= OnWarning;
        }

        private void OnWarning(LogWarningMessageEventArgs args)
        {
            _messages.Add(args.message);
        }
    }
}
