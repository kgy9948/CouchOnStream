# CouchOn Stream

(옛 이름: PlayNowStream · Formerly PlayNowStream)

**게임 스트리밍만 하는 CouchOn.** 콘솔 홈이나 게임 라이브러리 없이, 이 PC 를 다른 기기로 보내거나 다른 PC 의 게임을 여기서 플레이합니다.

🌐 https://kgy9948.github.io/CouchOnStream/ · ⬇ [Windows](https://github.com/kgy9948/CouchOnStream/releases/latest) · [Android](https://github.com/kgy9948/CouchOnAndroid/releases/latest) (`CouchOn-Stream-버전-arm64-v8a.apk`)

## 쓰는 법
1. 게임이 있는 PC 에 설치하고 **이 PC 공유 › 이 PC 공유 시작**을 누릅니다.
2. 플레이할 PC 나 휴대폰에도 설치하고, 목록에 나타난 PC 를 고릅니다.
3. 화면에 나온 숫자 4자리를 게임 PC 에 넣습니다. 처음 한 번만 합니다.

집 밖에서 쓰려면 게임 PC 에서 **밖에서 연결**을 켜고, 연결 코드를 플레이할 기기의 **PC 추가**에 넣으세요.

## 기능
- **접속:** 같은 네트워크의 PC 자동 찾기, 주소 · 연결 코드로 추가, 앱 · 게임 고르기, 이어서 하기 · 끝내기, PC 켜기 (Wake-on-LAN), 가상 화면
- **공유:** 부팅 때 자동 시작(로그인 전에도 접속), PIN 창 자동 표시, 기기별 권한, 접속한 기기에 해상도 맞추고 되돌리기, 소리 나는 곳 고르기
- **밖에서 연결:** 공유기 설정 없이 직접 연결 (P2P, AES-256-GCM). 중계 서버가 없어서 양쪽이 모두 대칭 NAT 이면 연결되지 않습니다
- **화질:** 균형 · 저지연 · 고화질 · 데이터 절약, 해상도 · 프레임 · 비트레이트, H.264 · HEVC · AV1, HDR, YUV 4:4:4, 5.1 · 7.1 채널
- **끊겼을 때:** 접속 중에 네트워크가 끊기면 같은 게임으로 알아서 다시 잇기(자주 끊기면 화질을 낮춤), PC 까지 길 재 보기, PC 마다 다른 화질, 정한 시간만 주는 친구 자리
- **조작:** 게임패드 여러 개, 게임용 · 작업용 마우스, Windows 키 보내기, 복사한 글 함께 쓰기, 게임패드로 앱 다루기
- **호환:** CouchOn · StreamOn · Sunshine · Apollo 의 PC 에 접속할 수 있고, 이 PC 에는 Moonlight · Artemis · CouchOn 앱으로도 접속할 수 있습니다

## CLI
```
couchonstream list --find                  # PC 목록 (같은 망에서 찾기)
couchonstream add 192.168.0.10             # 주소나 연결 코드로 추가
couchonstream pair MyPC
couchonstream connect MyPC "Steam Big Picture"
couchonstream apps MyPC · quit MyPC · wake MyPC
couchonstream pin 1234                     # 이 PC 에 연결하려는 기기의 PIN
couchonstream p2p on | off | code | new
```

## 빌드
- 앱: `dotnet build -c Release` (.NET Framework 4.8). `viewer` 폴더에 화면 받기 프로그램이 있어야 접속할 수 있습니다.
- 화면 받기 프로그램: [PlayNowStreamEngine](https://github.com/kgy9948/PlayNowStreamEngine) 의 `scripts\build-pns.bat` (Visual Studio 2022, Qt 6.11). 나온 `build\viewer` 를 여기 `viewer` 로 복사합니다.
- 시험: `CouchOnStream.exe selftest`

## 라이선스
GPL-3.0. 화면 받기는 [Moonlight](https://github.com/moonlight-stream/moonlight-qt), 공유는 [Apollo](https://github.com/ClassicOldSong/Apollo) · [Sunshine](https://github.com/LizardByte/Sunshine) 을 바탕으로 만들었습니다. 자세한 것은 [NOTICE](NOTICE) 에 있습니다.

연락처: kgy9948@naver.com · X [@daenamu_Labs](https://x.com/daenamu_Labs)

## English
CouchOn Stream is CouchOn with only the game streaming left in. Share this PC with your phone, tablet or another PC, or play another PC's games here, without a console home or game library. Install it on the PC with your games and press **Share this PC › Start sharing this PC**, install it on the device you play on, pick the PC and enter the 4-digit PIN once. It finds PCs on your network, connects from outside with a connection code (direct P2P, no router settings, no relay), wakes PCs, supports virtual displays, H.264 / HEVC / AV1, HDR, surround sound, several gamepads and a shared text clipboard. It works with StreamOn, Sunshine and Apollo hosts and with Moonlight and Artemis clients. GPL-3.0, based on Moonlight, Apollo and Sunshine.
