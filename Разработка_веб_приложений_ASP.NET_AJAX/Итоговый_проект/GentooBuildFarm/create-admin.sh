#!/usr/bin/env bash
set -Eeuo pipefail

PROJECT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
cd "$PROJECT_DIR"

PROJECT_FILE="GentooBuildFarm.csproj"
APP_DLL="bin/Debug/net10.0/GentooBuildFarm.dll"

if [[ ! -f "$PROJECT_FILE" ]]; then
  echo "Ошибка: не найден $PROJECT_FILE."
  echo "Положите create-admin.sh в каталог GentooBuildFarm."
  exit 1
fi

if ! command -v dotnet >/dev/null 2>&1; then
  echo "Ошибка: .NET SDK не найден. Установите .NET 10 SDK."
  exit 1
fi

read -r -p "Email администратора: " ADMIN_EMAIL
if [[ -z "$ADMIN_EMAIL" || "$ADMIN_EMAIL" != *@*.* ]]; then
  echo "Ошибка: укажите корректный email."
  exit 1
fi

read -r -s -p "Пароль администратора: " ADMIN_PASSWORD
echo
read -r -s -p "Повторите пароль: " ADMIN_PASSWORD_CONFIRM
echo

if [[ "$ADMIN_PASSWORD" != "$ADMIN_PASSWORD_CONFIRM" ]]; then
  echo "Ошибка: пароли не совпадают."
  exit 1
fi

if (( ${#ADMIN_PASSWORD} < 8 )) ||
   [[ ! "$ADMIN_PASSWORD" =~ [A-Z] ]] ||
   [[ ! "$ADMIN_PASSWORD" =~ [a-z] ]] ||
   [[ ! "$ADMIN_PASSWORD" =~ [0-9] ]] ||
   [[ ! "$ADMIN_PASSWORD" =~ [^a-zA-Z0-9] ]]; then
  echo "Ошибка: пароль должен содержать минимум 8 символов,"
  echo "заглавную и строчную латинские буквы, цифру и спецсимвол."
  exit 1
fi

echo
echo "Сборка проекта..."
dotnet build "$PROJECT_FILE" --configuration Debug

if [[ ! -f "$APP_DLL" ]]; then
  echo "Ошибка: после сборки не найден $APP_DLL."
  exit 1
fi

LOG_FILE="$(mktemp)"
APP_PID=""

cleanup() {
  if [[ -n "${APP_PID:-}" ]] && kill -0 "$APP_PID" 2>/dev/null; then
    kill "$APP_PID" 2>/dev/null || true
    wait "$APP_PID" 2>/dev/null || true
  fi
  rm -f "$LOG_FILE"
}
trap cleanup EXIT INT TERM

echo
echo "Инициализация Identity и создание администратора..."
echo "Приложение временно запустится на локальном случайном порту."

SEED_ADMIN_EMAIL="$ADMIN_EMAIL" \
SEED_ADMIN_PASSWORD="$ADMIN_PASSWORD" \
ASPNETCORE_URLS="http://127.0.0.1:0" \
dotnet "$APP_DLL" >"$LOG_FILE" 2>&1 &
APP_PID=$!

unset ADMIN_PASSWORD ADMIN_PASSWORD_CONFIRM

READY=0
for _ in $(seq 1 60); do
  if grep -q "Now listening on:" "$LOG_FILE"; then
    READY=1
    break
  fi
  if ! kill -0 "$APP_PID" 2>/dev/null; then
    break
  fi
  sleep 1
done

if [[ "$READY" -ne 1 ]]; then
  echo "Ошибка: приложение не завершило запуск. Последние сообщения:"
  tail -n 50 "$LOG_FILE"
  exit 1
fi

kill "$APP_PID" 2>/dev/null || true
wait "$APP_PID" 2>/dev/null || true
APP_PID=""
