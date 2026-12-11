using OneApp.Push;

// Sends one push to a device for the device checks, through the same sender an app's server uses. Nothing secret is printed.
//   PushSend fcm <registration token> <title|-> <body|-> [key=value ...]     the service account file is FCM_SA_FILE
//   PushSend apns <device token> <title|-> <body|-> [key=value ...]          APNS_KEY_FILE (.p8), APNS_KEY_ID, APNS_TEAM_ID, APNS_TOPIC (the bundle id);
//                                                                            sandbox unless APNS_PRODUCTION=1
// A "-" title and body make a silent message. The exit code is 0 when the service accepted the message.
if (args.Length < 4)
{
    Console.Error.WriteLine("usage: PushSend fcm|apns <token> <title|-> <body|-> [key=value ...]");
    return 2;
}

var title = args[2] == "-" ? null : args[2];
var body = args[3] == "-" ? null : args[3];
var data = args.Skip(4).Select(a => a.Split('=', 2)).Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1]);
// APNs wants a silent push declared as a background push.
var message = new PushMessage { Title = title, Body = body, Data = data, Apns = args[0] == "apns" && title is null && body is null ? new ApnsOptions { PushType = ApnsPushType.Background } : null };

static string Need(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : throw new InvalidOperationException("set " + name);

PushResult result;
if (args[0] == "fcm")
{
    using var account = FcmServiceAccount.FromFile(Need("FCM_SA_FILE"));
    using var fcm = new FcmClient(account);
    result = await fcm.SendAsync(args[1], message);
}
else
{
    using var key = ApnsKey.FromFile(Need("APNS_KEY_FILE"), Need("APNS_KEY_ID"), Need("APNS_TEAM_ID"));
    using var apns = new ApnsClient(key, Need("APNS_TOPIC"), Environment.GetEnvironmentVariable("APNS_PRODUCTION") == "1" ? ApnsEnvironment.Production : ApnsEnvironment.Sandbox);
    result = await apns.SendAsync(args[1], message);
}

Console.WriteLine($"{args[0]}: succeeded={result.Succeeded} status={result.StatusCode} error={result.Error} reason={result.Reason} id={result.MessageId}");
return result.Succeeded ? 0 : 1;
