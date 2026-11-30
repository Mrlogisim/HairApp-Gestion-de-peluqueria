namespace HairApp.Services
{
    public class ServiceResult
    {
        public bool Succeeded { get; protected set; }
        public string Message { get; protected set; } = string.Empty;
        public Dictionary<string, string> FieldErrors { get; } = new();

        public static ServiceResult Ok(string message) => new()
        {
            Succeeded = true,
            Message = message
        };

        public static ServiceResult Fail(string message, string? field = null)
        {
            var result = new ServiceResult
            {
                Succeeded = false,
                Message = message
            };
            if (!string.IsNullOrWhiteSpace(field))
                result.FieldErrors[field] = message;
            return result;
        }
    }

    public class ServiceResult<T> : ServiceResult
    {
        public T? Data { get; protected set; }

        public static ServiceResult<T> Ok(T data, string message) => new()
        {
            Succeeded = true,
            Data = data,
            Message = message
        };

        public new static ServiceResult<T> Fail(string message, string? field = null)
        {
            var result = new ServiceResult<T>
            {
                Succeeded = false,
                Message = message
            };
            if (!string.IsNullOrWhiteSpace(field))
                result.FieldErrors[field] = message;
            return result;
        }
    }
}
