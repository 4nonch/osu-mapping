.PHONY: build run check-update

build:
	dotnet build osu.Desktop -p:UseCurrentRuntimeIdentifier=true

run:
	dotnet run --project osu.Desktop -p:UseCurrentRuntimeIdentifier=true

# Show the newest official release and the one master is based on.
check-update:
	@git fetch -q --tags upstream
	@latest=$$(git tag --sort=-creatordate | grep -v -- - | grep -v / | head -1); \
	current=$$(git describe --tags --abbrev=0 --exclude '*-*' --exclude '*/*' master); \
	echo "latest:  $$latest"; \
	echo "current: $$current"; \
	if [ "$$latest" = "$$current" ]; then echo "Up to date."; else echo "New release available."; fi
