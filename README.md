# AR

CurseForge 모드팩에 연결된 Minecraft Java 서버를 준비하고, 친구용 런처에 접속 상태와 정확한 모드팩 버전을 알려 주는 서비스입니다.

현재 구현된 MVP는 Windows 서버용 관리 API와 친구용 Prism Launcher 연동 클라이언트입니다.

## 현재 기능

- 서버팩 ZIP의 안전한 압축 해제(경로 탈출 차단)
- `run.bat`, `start.bat`, `server.jar` 자동 감지
- Minecraft EULA 명시적 동의 처리
- 서버 프로세스 시작, 정상 종료 및 30초 후 강제 종료
- `Done (...)!` 로그 기반 준비 완료 감지
- 최근 로그 200줄과 서버 상태 조회
- CurseForge `projectId`/`fileId`를 친구용 공개 API로 제공
- 쓰기 작업을 고정 시간 비교 관리자 토큰으로 보호
- CurseForge API 키를 서버에만 보관하고 친구에게는 지정 모드팩의 다운로드 주소만 제공
- 서버 준비 상태 확인 후 Prism Launcher로 자동 접속
- 모드팩 버전이 바뀌면 새 ZIP을 받고 Prism 가져오기를 다시 실행

## 실행

PowerShell에서 16자 이상의 임의 관리자 토큰을 지정합니다.

```powershell
$env:AR_ADMIN_TOKEN = "replace-with-a-long-random-token"
$env:AR_CURSEFORGE_API_KEY = "your-curseforge-api-key"
dotnet run --project .\src\AR.Server.Api
```

상태 API는 기본적으로 `5080` 포트를 사용합니다.

```powershell
Invoke-RestMethod http://localhost:5080/api/health
Invoke-RestMethod http://localhost:5080/api/server
```

## 서버팩 등록

`curseForgeProjectId`와 `curseForgeFileId`는 친구들이 설치해야 할 **클라이언트 모드팩의 정확한 파일 버전**입니다. `eulaAccepted`는 관리자가 [Minecraft EULA](https://www.minecraft.net/eula)에 동의한 경우에만 `true`로 설정하세요.

```powershell
$headers = @{ "X-AR-Admin-Token" = $env:AR_ADMIN_TOKEN }
$body = @{
  zipPath = "C:\\Minecraft\\ServerPack.zip"
  id = "friends-server"
  displayName = "친구 모드 서버"
  publicAddress = "example.com"
  port = 25565
  curseForgeProjectId = 123456
  curseForgeFileId = 654321
  eulaAccepted = $true
  minimumMemoryMb = 2048
  maximumMemoryMb = 6144
  javaPath = "java"
} | ConvertTo-Json

Invoke-RestMethod http://localhost:5080/api/admin/server/install `
  -Method Post -Headers $headers -ContentType "application/json" -Body $body
```

## 시작과 종료

```powershell
Invoke-RestMethod http://localhost:5080/api/admin/server/start -Method Post -Headers $headers
Invoke-RestMethod http://localhost:5080/api/admin/server -Headers $headers
Invoke-RestMethod http://localhost:5080/api/admin/server/stop -Method Post -Headers $headers
```

인터넷에 직접 노출할 때는 HTTPS 리버스 프록시, 방화벽, 충분히 긴 관리자 토큰을 사용해야 합니다. 서버팩의 `.bat` 파일은 임의 코드를 실행할 수 있으므로 신뢰하는 서버팩만 등록하세요.

## 친구용 클라이언트

클라이언트는 [Prism Launcher](https://prismlauncher.org/)에 로그인된 정품 Minecraft 계정을 사용합니다. Microsoft 비밀번호나 인증 토큰은 AR 서버로 전송되지 않습니다.

```powershell
dotnet run --project .\src\AR.Client
```

첫 실행 시 실행 파일 옆에 `client-settings.json`이 생성됩니다. `serverBaseUrl`을 친구가 접근할 수 있는 AR 서버 주소로 바꾸고 다시 실행합니다.

```json
{
  "serverBaseUrl": "https://ar.example.com",
  "prismLauncherPath": "C:\\Program Files\\PrismLauncher\\prismlauncher.exe",
  "prismDataRoot": null,
  "instanceId": null,
  "installedCurseForgeFileId": null
}
```

일반적인 위치에 설치된 Prism Launcher는 자동으로 발견됩니다. 최초 접속 또는 모드팩 버전 변경 시에는 Prism의 가져오기 화면에서 한 번 확인해야 합니다. 가져오기가 끝나면 생성된 인스턴스를 자동으로 기억하고 즉시 서버 접속을 요청합니다. 같은 모드팩 버전으로 다음에 실행할 때는 가져오기 없이 바로 접속합니다.

Prism Launcher는 공식적으로 `--import`, `--launch`, `--server` 명령행 옵션을 제공합니다. 자세한 내용은 [Prism Launcher CLI 문서](https://prismlauncher.org/wiki/getting-started/command-line-interface/)를 참고하세요.

## 검증

외부 테스트 패키지 없이 실행되는 테스트 프로젝트가 포함되어 있습니다.

```powershell
dotnet build .\AR.sln
dotnet run --project .\tests\AR.Server.Tests
```

## 다음 단계

1. Avalonia 기반 관리자 및 친구용 UI
2. 설치 파일 생성과 자동 업데이트 서명 검증
3. 여러 서버 프로필과 월드 백업
4. 모드팩 업데이트 시 기존 사용자 설정·맵 보존 정책
5. 선택 사항으로 독립 Microsoft OAuth 및 OS 보안 저장소
