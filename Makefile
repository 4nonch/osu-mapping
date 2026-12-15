.PHONY: build run check-update

build:
	dotnet build osu.Desktop -p:UseCurrentRuntimeIdentifier=true

run:
	dotnet run --project osu.Desktop -p:UseCurrentRuntimeIdentifier=true

# Show the newest official release and the one master is based on.
# Official releases are the tags ending in -lazer (see UPDATING.md).
check-update:
	@git fetch -q --tags upstream
	@latest=$$(git tag -l '*-lazer' --sort=-creatordate | head -1); \
	current=$$(git tag --merged master -l '*-lazer' --sort=-v:refname | sed -n 1p); \
	echo "latest:  $$latest"; \
	echo "current: $$current"; \
	if [ "$$latest" = "$$current" ]; then echo "Up to date."; else echo "New release available."; fi
