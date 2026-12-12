using TfToSsd.Contracts.Elevation;

Console.WriteLine($"TfToSsd Elevator，协议版本 {ElevationProtocol.Version}（S0 骨架）");
Console.WriteLine("S0 不执行任何特权操作。正式版本仅接受协议版本、白名单、nonce 与调用方校验全部通过的请求。");
return 0;
