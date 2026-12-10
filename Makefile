.PHONY: build run

build:
	dotnet build osu.Desktop

run:
	dotnet run --project osu.Desktop
