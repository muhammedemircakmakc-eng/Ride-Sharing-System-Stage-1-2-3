using System;

namespace RideSharing.Domain.Exceptions
{
    public class RideDomainException : Exception
    {
        public RideDomainException(string message) : base(message) { }
    }

    public class DriverUnavailableException : RideDomainException
    {
        public DriverUnavailableException(string message) : base(message) { }
    }

    public class InvalidRideStateException : RideDomainException
    {
        public InvalidRideStateException(string message) : base(message) { }
    }

    public class InvalidFareException : RideDomainException
    {
        public InvalidFareException(string message) : base(message) { }
    }
}