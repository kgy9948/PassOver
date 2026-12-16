#!/bin/bash
# ShareNow 릴리스 파일 → release/
#   ShareNow-<ver>-Setup.exe · ShareNow-<ver>-Portable.zip · ShareNow-<ver>.apk
#   sharenow-<ver>-win-x64.exe · sharenow-<ver>-linux-x64 · sharenow-<ver>-linux-arm64 · sharenow-<ver>-osx-arm64
#   bash tools/package.sh   (설치 프로그램 껍데기: NowKit 와 같은 G:\as\pc-link\installer)
set -e
ROOT=$(cd "$(dirname "$0")/.." && pwd)
VER=$(grep -oP '(?<=<Version>)[^<]+' "$ROOT/pc/ShareNow.csproj")
OUT=$ROOT/release; STAGE=$OUT/stage; INS=${INSTALLER:-/g/as/pc-link/installer}
rm -rf "$STAGE"; mkdir -p "$STAGE"
echo "ShareNow $VER"

# 1) PC 앱 (한 파일) + 명령줄 sharenow.exe
dotnet publish "$ROOT/pc/ShareNow.csproj" -c Release -nologo -v q -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o "$(cygpath -w "$STAGE")"
for rid in win-x64 linux-x64 linux-arm64 osx-arm64; do
  dotnet publish "$ROOT/cli/sharenow.csproj" -c Release -r $rid -nologo -v q -o "$(cygpath -w "$OUT/cli-$rid")"
done
cp "$OUT/cli-win-x64/sharenow.exe" "$STAGE/sharenow-cli.exe"   # ShareNow.exe 와 이름이 겹치지 않게 (Windows 는 대소문자 구분 없음)
rm -f "$STAGE"/*.pdb "$STAGE"/*.xml
cp "$ROOT/LICENSE" "$STAGE/"
cp "$OUT/cli-win-x64/sharenow.exe" "$OUT/sharenow-$VER-win-x64.exe"
for rid in linux-x64 linux-arm64 osx-arm64; do cp "$OUT/cli-$rid/sharenow" "$OUT/sharenow-$VER-$rid"; done
rm -rf "$OUT"/cli-*

# 2) 설치 파일
( cd "$INS" && dotnet build Setup.csproj -c Release -nologo -v q "-p:Product=ShareNow" "-p:ProductIcon=$(cygpath -w "$ROOT/pc/app.ico")" -o "$(cygpath -w "$INS/out/ShareNow")" 2>&1 | grep -E " error " || true )
sed "s/{ver}/$VER/g" "$ROOT/pc/setup.ini" > "$OUT/setup.ini"
python "$(cygpath -w "$INS/make_setup.py")" "$(cygpath -w "$INS/out/ShareNow/ShareNow-Setup.exe")" "$(cygpath -w "$OUT/ShareNow-$VER-Setup.exe")" "$(cygpath -w "$OUT/setup.ini")" "app=$(cygpath -w "$STAGE")"

# 3) 포터블 (exe 옆 portable.txt → 설정을 exe 옆 data 에)
P="$OUT/ShareNow-$VER-Portable"; rm -rf "$P"; mkdir -p "$P"; cp -r "$STAGE"/* "$P/"
echo "This file makes ShareNow keep its settings in the data folder next to the exe (portable). / 이 파일이 있으면 설정을 exe 옆 data 폴더에 저장합니다." > "$P/portable.txt"
rm -f "$P.zip"; ( cd "$P" && powershell -NoProfile -Command "Compress-Archive -Path * -DestinationPath '$(cygpath -w "$P.zip")' -Force" ); rm -rf "$P"

# 4) Android
( cd "$ROOT/android" && ./gradlew.bat assembleRelease --no-daemon -q )
cp "$ROOT/android/app/build/outputs/apk/release/app-release.apk" "$OUT/ShareNow-$VER.apk"
ls -la "$OUT" | grep -E "ShareNow-$VER|sharenow-$VER"
