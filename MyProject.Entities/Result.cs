namespace MyProject.Entities
{
    public class Result
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;

        public Result(bool success, string message = "")
        {
            Success = success;
            Message = message;
        }

        public static Result Ok(string message = "") => new Result(true, message);
        public static Result Fail(string message) => new Result(false, message);
    }

    public class DataResult<T> : Result
    {
        public T Data { get; set; }

        public DataResult(bool success, T data, string message = "") : base(success, message)
        {
            Data = data;
        }

        public static DataResult<T> Ok(T data, string message = "") => new DataResult<T>(true, data, message);
        public static new DataResult<T> Fail(string message) => new DataResult<T>(false, default, message);
    }
}
