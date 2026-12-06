namespace e_commerce.Exceptions;

// Exceptions with a meaning. Services throw them; ApiExceptionHandler turns them into the right HTTP status
// for /api requests, so controllers don't need try/catch blocks.
//
//   NotFoundException      -> 404  (the thing asked for does not exist, or is not yours)
//   ForbiddenException     -> 403  (logged in, but not allowed to do this)
//   BusinessRuleException  -> 409  (valid request, but a shop rule says no: out of stock, order already shipped...)
//   ArgumentException      -> 400  (invalid input: missing name, negative price...)  [built-in .NET type]

public class NotFoundException : Exception
{
    public NotFoundException(string message) : base(message) { }
}

public class ForbiddenException : Exception
{
    public ForbiddenException(string message = "You do not have permission to do this.") : base(message) { }
}

public class BusinessRuleException : Exception
{
    public BusinessRuleException(string message) : base(message) { }
}
