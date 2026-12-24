#!/bin/bash
# PassOver 릴리스 파일 → release/
#   PassOver-<ver>-Setup.exe · PassOver-<ver>-Portable.zip · PassOver-<ver>.apk
#   passover-<ver>-win-x64.exe · passover-<ver>-linux-x64 · passover-<ver>-linux-arm64 · passover-<ver>-osx-arm64
#   bash tools/package.sh   (설치 프로그램 껍데기: NowKit 와 같은 G:\as\pc-link\installer)
set -e
ROOT=$(cd "$(dirname "$0")/.." && pwd)
VER=$(grep -oP '(?<=<Version>)[^<]+' "$ROOT/pc/PassOver.csproj")
OUT=${OUT:-/g/as/github/_release/PassOver}; STAGE=$OUT/stage; INS=${INSTALLER:-/g/as/pc-link/installer}
rm -rf "$STAGE"; mkdir -p "$STAGE"
echo "PassOver $VER"

# 1) PC 앱 (한 파일) + 명령줄 passover.exe
dotnet publish "$ROOT/pc/PassOver.csproj" -c Release -nologo -v q -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o "$(cygpath -w "$STAGE")"
for rid in win-x64 linux-x64 linux-arm64 osx-arm64; do
  dotnet publish "$ROOT/cli/passover.csproj" -c Release -r $rid -nologo -v q -o "$(cygpath -w "$OUT/cli-$rid")"
done
cp "$OUT/cli-win-x64/passover.exe" "$STAGE/passover-cli.exe"   # PassOver.exe 와 이름이 겹치지 않게 (Windows 는 대소문자 구분 없음)
printf '@"%%~dp0passover-cli.exe" %%*\r\n' > "$STAGE/sharenow-cli.cmd"   # 옛 명령 이름으로 적어 둔 스크립트가 멈추지 않게
rm -f "$STAGE"/*.pdb "$STAGE"/*.xml
cp "$ROOT/LICENSE" "$STAGE/"
cp "$OUT/cli-win-x64/passover.exe" "$OUT/passover-$VER-win-x64.exe"
for rid in linux-x64 linux-arm64 osx-arm64; do cp "$OUT/cli-$rid/passover" "$OUT/passover-$VER-$rid"; done
rm -rf "$OUT"/cli-*

# 2) 설치 파일
LK=$INS/obj.lock; until mkdir "$LK" 2>/dev/null; do [ -n "$(find "$LK" -maxdepth 0 -mmin +5 2>/dev/null)" ] && rmdir "$LK"; sleep 1; done; trap 'rmdir "$LK" 2>/dev/null' EXIT   # 여러 앱을 동시에 묶을 때 installer/obj 가 섞이지 않게
( cd "$INS" && dotnet build Setup.csproj -c Release -nologo -v q "-p:Product=PassOver" "-p:ProductIcon=$(cygpath -w "$ROOT/pc/app.ico")" -o "$(cygpath -w "$INS/out/PassOver")" 2>&1 | grep -E " error " || true )
rmdir "$LK"; trap - EXIT
sed "s/{ver}/$VER/g" "$ROOT/pc/setup.ini" > "$OUT/setup.ini"
python "$(cygpath -w "$INS/make_setup.py")" "$(cygpath -w "$INS/out/PassOver/PassOver-Setup.exe")" "$(cygpath -w "$OUT/PassOver-$VER-Setup.exe")" "$(cygpath -w "$OUT/setup.ini")" "app=$(cygpath -w "$STAGE")"

# 3) 포터블 (exe 옆 portable.txt → 설정을 exe 옆 data 에)
P="$OUT/PassOver-$VER-Portable"; rm -rf "$P"; mkdir -p "$P"; cp -r "$STAGE"/* "$P/"
echo "This file makes PassOver keep its settings in the data folder next to the exe (portable). / 이 파일이 있으면 설정을 exe 옆 data 폴더에 저장합니다." > "$P/portable.txt"
rm -f "$P.zip"; ( cd "$P" && powershell -NoProfile -Command "Compress-Archive -Path * -DestinationPath '$(cygpath -w "$P.zip")' -Force" ); rm -rf "$P"

# 4) Android
( cd "$ROOT/android" && ./gradlew.bat assembleRelease --no-daemon -q )
cp "$ROOT/android/app/build/outputs/apk/release/app-release.apk" "$OUT/PassOver-$VER.apk"
ls -la "$OUT" | grep -E "PassOver-$VER|passover-$VER"
