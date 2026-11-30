-- LevelPopup (test minimal) : fenetre de fin de niveau, affichee quand le serveur envoie LevelFinished
local Players = game:GetService("Players")
local ReplicatedStorage = game:GetService("ReplicatedStorage")
local TweenService = game:GetService("TweenService")

local player = Players.LocalPlayer
local levelFinished = ReplicatedStorage:WaitForChild("LevelFinished")

local gui = Instance.new("ScreenGui")
gui.Name = "LevelFinishedPopup"
gui.ResetOnSpawn = false
gui.Enabled = false
gui.Parent = player:WaitForChild("PlayerGui")

-- Fond assombri sur tout l'ecran
local backdrop = Instance.new("Frame")
backdrop.Size = UDim2.fromScale(1, 1)
backdrop.BackgroundColor3 = Color3.new(0, 0, 0)
backdrop.BackgroundTransparency = 0.5
backdrop.Parent = gui

-- Fenetre centree
local panel = Instance.new("Frame")
panel.Size = UDim2.fromOffset(420, 280)
panel.AnchorPoint = Vector2.new(0.5, 0.5)
panel.Position = UDim2.fromScale(0.5, 0.5)
panel.BackgroundColor3 = Color3.fromRGB(30, 35, 50)
panel.Parent = backdrop

local corner = Instance.new("UICorner")
corner.CornerRadius = UDim.new(0, 16)
corner.Parent = panel

local scale = Instance.new("UIScale")
scale.Scale = 0.8
scale.Parent = panel

local function label(name, text, y, size, color)
	local l = Instance.new("TextLabel")
	l.Name = name
	l.Size = UDim2.new(1, -40, 0, size)
	l.Position = UDim2.new(0, 20, 0, y)
	l.BackgroundTransparency = 1
	l.Font = Enum.Font.GothamBold
	l.TextScaled = true
	l.TextColor3 = color
	l.Text = text
	l.Parent = panel
	return l
end

label("Title", "Fin du niveau", 20, 56, Color3.fromRGB(255, 210, 60))
local subtitle = label("Subtitle", "", 100, 40, Color3.new(1, 1, 1))
local message = label("Message", "", 150, 40, Color3.fromRGB(180, 255, 200))

local button = Instance.new("TextButton")
button.Name = "Close"
button.Size = UDim2.fromOffset(160, 44)
button.AnchorPoint = Vector2.new(0.5, 1)
button.Position = UDim2.new(0.5, 0, 1, -20)
button.BackgroundColor3 = Color3.fromRGB(60, 160, 255)
button.Font = Enum.Font.GothamBold
button.TextScaled = true
button.TextColor3 = Color3.new(1, 1, 1)
button.Text = "Fermer"
button.Parent = panel

local buttonCorner = Instance.new("UICorner")
buttonCorner.CornerRadius = UDim.new(0, 10)
buttonCorner.Parent = button

button.Activated:Connect(function()
	gui.Enabled = false
end)

levelFinished.OnClientEvent:Connect(function(collected, total)
	subtitle.Text = "Pieces ramassees : " .. collected .. " / " .. total
	message.Text = "Bravo, toutes les pieces sont recuperees !"
	gui.Enabled = true

	-- Apparition animee : la fenetre grandit jusqu'a sa taille normale
	scale.Scale = 0.8
	TweenService:Create(scale, TweenInfo.new(0.25, Enum.EasingStyle.Back, Enum.EasingDirection.Out), { Scale = 1 }):Play()
end)
