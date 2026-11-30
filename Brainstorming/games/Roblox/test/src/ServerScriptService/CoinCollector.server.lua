-- CoinCollector (test minimal)
local Players = game:GetService("Players")
local RunService = game:GetService("RunService")
local ReplicatedStorage = game:GetService("ReplicatedStorage")

local area = workspace:WaitForChild("MinimalTest")
local coinsFolder = area:WaitForChild("Coins")
local RESPAWN_DELAY = 5

-- Evenement envoye au joueur quand il termine le niveau (affiche la pop-up cote client)
local levelFinished = ReplicatedStorage:FindFirstChild("LevelFinished")
if not levelFinished then
	levelFinished = Instance.new("RemoteEvent")
	levelFinished.Name = "LevelFinished"
	levelFinished.Parent = ReplicatedStorage
end

local coins = {}
for _, coin in coinsFolder:GetChildren() do
	table.insert(coins, { part = coin, base = coin.CFrame })
end

local function countCollected()
	local n = 0
	for _, entry in coins do
		if entry.part:GetAttribute("Collected") then
			n += 1
		end
	end
	return n
end

-- Remet toutes les pieces en place (utilise apres une mort)
local function resetCoins()
	for _, entry in coins do
		entry.part:SetAttribute("Collected", false)
		entry.part.Transparency = 0
		entry.part.CanTouch = true
	end
end

local function collect(entry, player)
	local part = entry.part
	if part:GetAttribute("Collected") then
		return
	end
	part:SetAttribute("Collected", true)
	part.Transparency = 1
	part.CanTouch = false

	local leaderstats = player:FindFirstChild("leaderstats")
	local coinCount = leaderstats and leaderstats:FindFirstChild("Coins")
	if coinCount then
		coinCount.Value += 1
	end

	if countCollected() == #coins then
		task.delay(RESPAWN_DELAY, resetCoins)
	end
end

-- Perte : toutes les pieces reapparaissent et le compteur du joueur repart de zero
local function resetProgress(player)
	resetCoins()
	player:SetAttribute("Finished", false)
	local leaderstats = player:FindFirstChild("leaderstats")
	local coinCount = leaderstats and leaderstats:FindFirstChild("Coins")
	if coinCount then
		coinCount.Value = 0
	end
end

local function watchCharacter(player, character)
	local humanoid = character:WaitForChild("Humanoid")
	humanoid.Died:Connect(function()
		resetProgress(player)
	end)
end

Players.PlayerAdded:Connect(function(player)
	local stats = Instance.new("Folder")
	stats.Name = "leaderstats"
	stats.Parent = player

	local coinCount = Instance.new("IntValue")
	coinCount.Name = "Coins"
	coinCount.Value = 0
	coinCount.Parent = stats

	player.CharacterAdded:Connect(function(character)
		watchCharacter(player, character)
	end)
end)

for _, entry in coins do
	entry.part:SetAttribute("Collected", false)
	entry.part.Touched:Connect(function(hit)
		local player = Players:GetPlayerFromCharacter(hit.Parent)
		-- Ignore le corps d'un personnage mort (il reste dans le monde jusqu'au respawn)
		local humanoid = hit.Parent:FindFirstChildOfClass("Humanoid")
		if player and humanoid and humanoid.Health > 0 then
			collect(entry, player)
		end
	end)
end

-- Arrivee : pop-up si le niveau est fini, sinon message avec le nombre de pieces manquantes
local exit = area:WaitForChild("Exit")
local function showHint(text)
	local hint = Instance.new("Hint")
	hint.Text = text
	hint.Parent = workspace
	task.delay(6, function()
		hint:Destroy()
	end)
end

exit.Touched:Connect(function(hit)
	local player = Players:GetPlayerFromCharacter(hit.Parent)
	local humanoid = hit.Parent:FindFirstChildOfClass("Humanoid")
	if not player or not humanoid or humanoid.Health <= 0 then
		return
	end
	local leaderstats = player:FindFirstChild("leaderstats")
	local coinCount = leaderstats and leaderstats:FindFirstChild("Coins")
	if not coinCount then
		return
	end
	local collected = coinCount.Value
	local total = #coins
	if collected == total then
		if not player:GetAttribute("Finished") then
			player:SetAttribute("Finished", true)
			levelFinished:FireClient(player, collected, total)
		end
	else
		showHint(collected .. "/" .. total .. " pieces ramassees. Il vous en manque " .. (total - collected) .. " : retournez les chercher !")
	end
end)

RunService.Heartbeat:Connect(function()
	local t = os.clock()
	for _, entry in coins do
		if not entry.part:GetAttribute("Collected") then
			entry.part.CFrame = CFrame.new(entry.base.Position) * CFrame.Angles(0, t * 2, 0) * entry.base.Rotation
		end
	end
end)
