-- Plain text only. GitHub release notes must never control URLs or installer arguments.
local ui = {}
function ui.notes(body, width)
	local rows = {}
	local function add(text, heading)
		rows[#rows+1] = { (heading and "^xEAC482" or "^7") .. text, height = heading and 19 or 16, x = 6 }
	end
	if type(body) ~= "string" then body = "" end
	local text = body
	if #body > 32768 then
		local stop = 32769
		while stop > 1 and body:byte(stop) >= 128 and body:byte(stop) < 192 do stop = stop - 1 end
		text = body:sub(1,stop-1)
	end
	for raw in (text.."\n"):gmatch("([^\n]*)\n") do
		local heading = raw:match("^#") ~= nil
		local line = raw:gsub("[%c%^]", " "):gsub("^#+%s*", ""):gsub("%*%*", ""):gsub("\96", "")
			:gsub("%[([^%]]+)%]%([^%)]+%)","%1"):gsub("https?://%S+",""):gsub("^%s*[%*%-]%s+","• ")
		local buf = ""
		for word in line:gmatch("%S+") do
			local nextText = buf == "" and word or buf .. " " .. word
			if DrawStringWidth(16,"VAR",nextText) > width then
				if buf ~= "" then add(buf,heading) end
				buf = ""
				for ch in word:gmatch("[%z\1-\127\194-\244][\128-\191]*") do
					if DrawStringWidth(16,"VAR",buf..ch) > width then add(buf,heading) buf = "" end
					buf = buf .. ch
					if #rows >= 80 then break end
				end
			else
				buf = nextText
			end
			if #rows >= 80 then break end
		end
		if buf ~= "" and #rows < 80 then add(buf,heading) end
		if #rows >= 80 then break end
	end
	if #rows >= 80 or #body > 32768 then add("… Полное описание доступно на GitHub.") end
	if #rows == 0 then add("Описание этого выпуска пока недоступно.") end
	return rows
end

local function button(x,y,w,label,action)
	return new("ButtonControl"):ButtonControl(nil,{x,y,w,26},label,action)
end
local function label(y,text,size)
	return new("LabelControl"):LabelControl(nil,{0,y,0,size or 15},text)
end
function ui.offer(app,release)
	local w = math.min(710,app.screenW or 710)
	local h = math.min(480,app.screenH or 480)
	local c = {}
	c.version = label(31, "Установлена  "..release.current:sub(2).."     →     Доступна  "..release.tag:sub(2),16)
	c.notes = new("TextListControl"):TextListControl(nil,{0,60,w-32,h-234},nil,ui.notes(release.notes,w-80))
	c.support = button(0,h-164,210,"Поддержать проект",function() app:OpenSupportPage() end)
	c.method = label(h-123,release.manifestSha and "Патч обновит файлы в этой папке. Если пропущены версии,\nможет понадобиться полный архив в соседней папке." or "Будет загружен полный архив.\nНовая версия откроется из соседней папки.")
	c.hint = label(h-82,"После загрузки сохраните билд и закройте PoB.")
	c.confirm = button(-85,h-43,150,"Скачать",function()
		app:ClosePopup()
		LoadModule("Modules/RuUpdate").install(release)
	end)
	c.cancel = button(85,h-43,150,"Позже",function() app:ClosePopup() end)
	return app:OpenPopup(w,h,"Что нового в русской PoB",c,nil,nil,"cancel")
end

function ui.start(app)
	if app.ruStartCounted or app.errorReadingSettings then return end
	app.ruStartCounted = true
	app.ruStarts = math.min(1000000, math.max(0,math.floor(tonumber(app.ruStarts) or 0))) + 1
	if app.ruStarts == 1 then
		table.insert(app.toastMessages, "Награды за задания теперь на дереве\nОткрываете старый билд? Проверьте награды\nна дереве пассивных умений перед сохранением.")
	end
	if not app.ruNoReminder and app.ruStarts >= (app.ruNextReminder or 10) then
		app.ruShowReminder = true
	end
end
function ui.remind(app)
	if not app.ruShowReminder or app.popups[1] or app.errorReadingSettings then return end
	app.ruShowReminder = nil
	local c = {}
	c.message = label(38, "Если русская PoB помогает вам собирать билды,\nвы можете поддержать перевод и разработку на Boosty.",16)
	c.free = label(88,"Программа и обновления остаются бесплатными.")
	c.never = new("CheckBoxControl"):CheckBoxControl(nil,{-96,123,20},"Больше не показывать",function(state) app.ruNoReminder = state end)
	c.never.labelRight = true
	local function close()
		app.ruNextReminder = app.ruStarts + 30
		app:ClosePopup()
	end
	c.support = button(-78,167,194,"Поддержать проект",function()
		close()
		app:OpenSupportPage()
	end)
	c.cancel = button(109,167,146,"Позже",close)
	return app:OpenPopup(550,213,"Поддержать русскую PoB",c,nil,nil,"cancel")
end
return ui
