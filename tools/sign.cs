// 업데이트 서명 도구. tools\release.ps1이 부른다.
//   dotnet run tools/sign.cs -- keygen 개인키.pem          개인 키를 만들고 공개 키를 출력한다
//   dotnet run tools/sign.cs -- public 개인키.pem          공개 키를 출력한다
//   dotnet run tools/sign.cs -- sign 개인키.pem 버전 설치파일 latest.json
#:property PublishAot=false
#:property JsonSerializerIsReflectionEnabledByDefault=true
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
if (args[0] == "keygen")
{
    using var f = new StreamWriter(new FileStream(args[1], FileMode.CreateNew)); // 이미 있는 키는 덮어쓰지 않는다
    f.Write(key.ExportPkcs8PrivateKeyPem());
}
else key.ImportFromPem(File.ReadAllText(args[1]));

if (args[0] != "sign")
{
    Console.WriteLine(Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()));
    return;
}
using var setup = File.OpenRead(args[3]);
var data = JsonSerializer.Serialize(new { version = args[2], sha256 = Convert.ToHexString(SHA256.HashData(setup)), size = setup.Length });
var signature = Convert.ToBase64String(key.SignData(Encoding.UTF8.GetBytes(data), HashAlgorithmName.SHA256));
File.WriteAllText(args[4], JsonSerializer.Serialize(new { data, signature }));
