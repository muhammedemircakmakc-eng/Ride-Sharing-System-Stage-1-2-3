using System;
using RideSharing.Domain.ValueObjects;

namespace RideSharing.Domain.Entities
{
    public sealed class OperationLog
    {
        public DateTime Timestamp { get; }
        public string OperationType { get; }
        public string EntityId { get; }
        public Money Amount { get; }
        public string ResultingState { get; }

        public OperationLog(DateTime timestamp, string operationType, string entityId, Money amount, string resultingState)
        {
            Timestamp = timestamp;
            OperationType = operationType;
            EntityId = entityId;
            Amount = amount;
            ResultingState = resultingState;
        }

        public override string ToString() =>
            $"{Timestamp:yyyy-MM-dd HH:mm:ss} | {OperationType} | {EntityId} | {Amount} | State: {ResultingState}";
    }
}