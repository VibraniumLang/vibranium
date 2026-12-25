WriteLine(ReadPortOrDefault("missing.conf") switch { Ok<int>(var port) => port, Err<IoError>(var e) => -1 });
static Result<int, IoError> ReadPortOrDefault(string path)
{
    if (!File.Exists(path)) return Ok(8080);
    if (File.ReadAllText(path).IsErr(out var raw, out var err)) return err;

    Option<int> parsed = Bytes.ParseInt(raw.AsUtf8().Trim());
    return parsed switch
    {
        Some<int>(var port) when port > 0 && port <= 65535 => Ok(port),
        _ => Err(new IoError(IoErrorKind.InvalidInput, IoOp.Read)),
    };
}
