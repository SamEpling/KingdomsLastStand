# Kingdom's Last Stand

Competitive 1v1 online tower defense built in Unity 6 with Netcode for GameObjects.
Every 3 enemies you kill sends a Raider into your opponent's lane. Last kingdom standing wins.

Sam Epling & Don Madden, IT 4030 Network Game Development


Assets/_Project/
  Scenes/        Main.unity
  Prefabs/Network/  Enemy.prefab, Tower.prefab (NetworkObjects)
  Scripts/
    Core/        GameBalance, MapBuilder, Visuals, InputUtil
    Networking/  ConnectionManager, MatchManager, ChatManager, PlayerData
    Gameplay/    Enemy, Tower, PlacementController
    UI/          GameUI
```
