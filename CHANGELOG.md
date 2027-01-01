# 변경 내역 · Changelog

## 1.2.0 (2027-01-02) — 알아서 다시 잇기 · PC 마다 화질 · Reconnects by itself, picture per PC
- **알아서 다시 잇기**: 접속 중에 네트워크가 끊기면 같은 PC 의 같은 게임으로 다시 잇습니다. 다섯 번까지 해 보고, 그 사이 '그만' 으로 멈출 수 있습니다. 5분 안에 세 번 끊기면 비트레이트를 한 단계 낮춥니다. 잇자마자 끊기는 일이 세 번 이어지면 멈춥니다. 조작 › 끊겼을 때에서 끌 수 있습니다
- **길 재 보기**: PC 의 더 보기 메뉴에서 왕복 시간과 흔들림을 재고 어울리는 화질을 권합니다 (전송 속도는 재지 않습니다)
- **이 PC 의 화질**: 집의 PC 는 고화질, 밖의 PC 는 데이터 절약처럼 PC 마다 다르게 정할 수 있습니다
- **친구 자리**: 연결한 기기에 30분~4시간 동안만 컨트롤러와 화면 보기를 허락합니다. 시간이 지나면 원래 권한으로 돌아갑니다

---
- **Reconnects by itself**: if the network drops while connected, it goes back to the same game on the same PC. It tries up to five times and you can press Stop. After three drops within 5 minutes the bitrate goes down one step. If it drops right after connecting three times in a row, it stops. Turn it off under Controls › When it drops or ends
- **Measure the connection**: in a PC's More menu, measures round trip and jitter and suggests a picture setting (transfer speed is not measured)
- **Picture for this PC**: for example high quality for the PC at home and data saver for the one far away
- **Guest seat**: allow a paired device the controller and viewing only, for 30 minutes to 4 hours. Then its earlier rights return

## 1.1.2 (2027-01-01) — 안전 업데이트 · Security update
- **안전 업데이트입니다. 꼭 업데이트해 주세요.** 스트리밍 프로그램(StreamOn)의 설정 페이지를 같은 네트워크의 다른 사람이 열 수 있던 문제를 막았습니다. CouchOn Stream 을 한 번 켜면 설정 페이지에 길고 임의로 만든 비밀번호가 정해집니다. 이미 직접 정한 비밀번호는 바꾸지 않습니다
- **웹 설정 비밀번호**: 이 PC 공유 에서 볼 수 있습니다. 이 Windows 사용자만 읽을 수 있게 보관합니다. 앱이 모르는 비밀번호가 있으면 알려 주고, 직접 정한 것이 아니라면 그 자리에서 초기화할 수 있습니다. 연결한 기기는 그대로입니다
- 밖에서 연결(P2P): 잘못 만든 요청이나 지나치게 많은 요청에 프로그램이 꺼지거나 느려지지 않게 했습니다
- 업데이트 파일은 공식 릴리스의 확인 값과 맞을 때만 설치합니다

---
- **Security update, please install it.** The settings page of the streaming program (StreamOn) could be opened by others in the same network. Start CouchOn Stream once and the page gets a long random password. A password you set yourself is not changed
- **Web settings password**: shown under Share this PC. It is stored so that only this Windows user can read it. If the page has a password the app does not know, the app tells you, and you can reset it there if it was not you. Paired devices stay
- Connect from outside (P2P): malformed or excessive requests no longer close or slow down the program
- Updates are installed only if they match the checksum of the official release

## 1.1.1 (2026-12-25) — 창 크기와 업데이트 고침 · Window size and update fixes
- CouchOnStream 창을 최대화 · 최소화했다가 되돌릴 때마다 길어지던 문제를 고쳤습니다
- 앱 안에서 업데이트하면 지금 쓰는 CouchOnStream 이 그 자리에서 바뀝니다. 모든 사용자용으로 폴더를 직접 골라 설치했을 때 사용자 폴더에 하나 더 깔리고 쓰던 것은 옛 버전으로 남던 문제를 고쳤습니다

---
- The CouchOnStream window no longer gets taller each time you restore it from maximised or minimised
- Updating from inside the app now replaces the CouchOnStream you use. If it was installed for all users in a folder of your choice, a second copy went into your user folder and the one in use stayed old

## 1.1.0 (2026-12-25) — 새 이름 CouchOn Stream · New name: CouchOn Stream
- **이름이 CouchOn Stream 으로 바뀌었습니다** (옛 이름 PlayNow Stream). 설정과 기록은 그대로 이어집니다. 연결한 PC, 화질 설정, 연결 코드도 그대로입니다.
- **공유 프로그램 PlayNow Host 의 새 이름은 StreamOn 입니다**. 이미 설치한 Host 는 다시 설치하지 않아도 됩니다. 앱 폴더에 남는 PlayNowStream.exe 는 그 Host 가 부르는 파일이니 지우지 마세요.
- **새 아이콘 · 시작 화면 · 색**: 아이콘과 시작 애니메이션을 새로 그리고, 버튼과 강조 색을 맞췄습니다.
- **업데이트한 뒤 다시 켜기**: 업데이트가 끝나면 앱을 다시 열지 고를 수 있습니다.

---
- **PlayNow Stream is now called CouchOn Stream.** Settings and history carry over, with your paired PCs, quality settings and connection code.
- **The sharing program PlayNow Host is now called StreamOn.** The Host you installed does not need a new installation. Leave the PlayNowStream.exe that stays in the app folder: that Host calls it.
- **New icon, start animation and colours**: buttons and highlights now match the new icon.
- **Reopen after updating**: choose whether the app opens again when an update is finished.

## 1.0.1

- 처음 연결할 때 PIN 을 맞게 넣어도 가끔(열여섯 번에 한 번쯤) 틀렸다고 나오던 문제를 고쳤습니다.
- 안드로이드용 PlayNow Stream 도 함께 나왔습니다.

---

- Pairing no longer says "wrong PIN" now and then (about 1 in 16) when the PIN was right.
- PlayNow Stream for Android is out too.

## 1.0.0

첫 버전입니다. PlayNow 에서 게임 스트리밍만 떼어 내 한 앱으로 만들었습니다.

- **다른 PC 에 접속:** 같은 네트워크의 PC 를 저절로 찾고, PIN 으로 한 번 연결하면 다음부터 바로 접속합니다. 앱 · 게임 고르기, 이어서 하기, 끝내기, PC 켜기(Wake-on-LAN), 가상 화면도 됩니다.
- **이 PC 공유:** 단추 하나로 공유 프로그램(PlayNow Host)을 설치하고 켭니다. 기기가 연결을 요청하면 PIN 창이 저절로 뜨고, 그 자리에서 권한을 정합니다.
- **밖에서 연결:** 연결 코드로 집 밖에서도 PC 끼리, 또는 휴대폰에서 직접 연결합니다. 이제 PC 에서 PC 로도 됩니다.
- **화질 · 조작:** 균형 · 저지연 · 고화질 · 데이터 절약 설정, HDR, 5.1 · 7.1 채널, 게임패드 여러 개, 복사한 글 함께 쓰기.
- 심플 다크 · 심플 라이트 · 자동 테마, 한국어 · English, 부팅 애니메이션(끌 수 있음), 앱 안에서 업데이트, 명령줄.

---

First version: only the game streaming part of PlayNow, in one app.

- **Connect to another PC:** finds PCs on your network, pair once with a PIN, then connect right away. Choose apps and games, resume, quit, turn a PC on (Wake-on-LAN) and use a virtual display.
- **Share this PC:** one button installs and starts the sharing program (PlayNow Host). When a device asks to pair, the PIN window opens by itself and you decide what it may do.
- **Connect from outside:** reach a PC directly from anywhere with a connection code, from a phone and now also from PC to PC.
- **Picture and controls:** Balanced, Low latency, High quality and Data saver, HDR, 5.1 / 7.1 sound, several gamepads, shared copied text.
- Simple dark, simple light and automatic themes, Korean and English, a startup animation you can turn off, updates inside the app, and a command line.
