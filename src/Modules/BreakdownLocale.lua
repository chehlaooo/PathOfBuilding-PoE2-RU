-- Display copies only: never rewrite actor breakdowns, modifiers or source IDs.
local locale = {}
local phrases = {
 {"Enemy physical damage reduction", "Снижение физического урона у противника"},
 {"Effective DPS modifier", "Множитель эффективного УВС"},
 {"Dot Damage Taken modifier", "Множитель получаемого постепенного урона"},
 {"Total Effective Dot Pool", "Эффективный запас против постепенного урона"},
 {"physical damage reduction", "снижение физического урона"},
 {"increased/reduced damage taken", "повышение/снижение получаемого урона"},
 {"more/less damage taken", "больше/меньше получаемого урона"},
 {"Condition: Hit Recently", "Условие: недавно наносили удар"},
 {"Condition: Effective", "Условие: эффективный расчёт"},
 {"Condition: Shocked", "Состояние: шок"},
}
function locale.text(text)
 if UILocale.language ~= 'ru' or type(text) ~= 'string' then return text end
 for _,pair in ipairs(phrases) do
  local pattern=pair[1]:gsub('([%%%^%$%(%)%.%[%]%*%+%-%?])','%%%1')
  text=text:gsub(pattern,function() return pair[2] end)
 end
 local value,kind=text:match('^(.-%%) (increased)$')
 if not value then value,kind=text:match('^(.-%%) (reduced)$') end
 if not value then value,kind=text:match('^(.-%%) (more)$') end
 if not value then value,kind=text:match('^(.-%%) (less)$') end
 if value then return value..' '..({increased='повышение',reduced='снижение',more='больше',less='меньше'})[kind] end
 return UILocale.translate(text)
end
local function sourceName(text,row,build)
 if type(text)~='string' or UILocale.language~='ru' then return text end
 if row.source=='Custom' then return text end
 if row.sourceNameNode then return UILocale.passiveName(build.spec.treeVersion,row.sourceNameNode) end
 local plain=StripEscapes(text)
 for _,item in pairs(build.itemsTab.items) do
  if item.name==plain then return (text:match('^%^x%x%x%x%x%x%x') or '')..UILocale.itemName(item) end
 end
 return UILocale.translate(text)
end
function locale.sections(sections,build)
 if UILocale.language~='ru' then return end
 for _,section in ipairs(sections) do
  if section.type=='TEXT' then
   local lines={}
   for i,line in ipairs(section.lines) do lines[i]=locale.text(line) end
   section.lines=lines
  elseif section.type=='TABLE' then
   local cols,rows={},{}
   for i,col in ipairs(section.colList) do
    cols[i]=copyTable(col,true);cols[i].label=UILocale.translate(col.label);cols[i].width=nil
   end
   for i,row in ipairs(section.rowList) do
    local display=copyTable(row,true) -- keep callbacks/mod/node references, copy display fields
    for _,col in ipairs(cols) do
     local key=col.key
     if key=='sourceName' or key=='sourceLabel' then display[key]=sourceName(row[key],row,build)
     elseif key=='skillName' and type(row[key])=='string' then display[key]=UILocale.effectCaption(row[key])
     elseif type(row[key])=='string' then display[key]=locale.text(row[key]) end
    end
    rows[i]=display
   end
   section.colList,section.rowList=cols,rows
  end
  if section.label then section.label=locale.text(section.label) end
  if section.footer then section.footer=locale.text(section.footer) end
 end
end
return locale
