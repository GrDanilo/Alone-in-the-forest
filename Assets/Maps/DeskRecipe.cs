using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using Forest.Phone;

namespace Forest.Maps
{
    public sealed partial class MapDesk
    {
        const string JsonFilter="Описание карты (*.aitf.json, *.json)\0*.json\0\0";
        Page recipeOrigin;
        MapRecipe recipe;
        string recipeError;

        void OpenRecipe()
        {
            recipeOrigin=page;
            Message("");
            Show(Page.Recipe);
        }
        void BackFromRecipe()
        {
            Message("");
            Show(recipeOrigin);
        }
        void PasteRecipe()=>ReadRecipe(GUIUtility.systemCopyBuffer);
        void ReadRecipe(string text)
        {
            recipe=null;
            recipeError=null;
            Message("");
            try { recipe=MapRecipe.Parse(text); }
            catch(Exception e) { recipeError=e.Message; }
            Show(Page.Recipe);
        }
        void LoadRecipe()
        {
            string path=WindowsFiles.Choose(filter:JsonFilter);
            if(path==null)return;
            using var stream=File.OpenRead(path);
            if(stream.Length>MapRecipe.Limit*4)throw new IOException("Слишком большой файл описания карты.");
            using var reader=new StreamReader(stream);
            ReadRecipe(reader.ReadToEnd());
        }
        void SaveRecipeText(bool guide)
        {
            string content=guide?File.ReadAllText(MapRecipe.GuidePath):recipe.json;
            string path=WindowsFiles.Choose(true,filter:guide?"Инструкция DeepSeek (*.txt)\0*.txt\0\0":JsonFilter,
                suffix:guide?"txt":"json");
            if(path==null)return;
            File.WriteAllText(path,content);
            Message("Сохранено • "+path);
        }
        void GenerateRecipe()=>StartCoroutine(CreateFromRecipe(recipe));
        IEnumerator CreateFromRecipe(MapRecipe input)
        {
            Show(Page.Busy);
            Message("Создаём рельеф, дороги и лес…");
            var work=Task.Run(input.Generate);
            while(!work.IsCompleted)yield return null;
            if(work.IsFaulted)
            {
                recipeError=work.Exception.GetBaseException().Message;
                Message("");
                Show(Page.Recipe);
                yield break;
            }
            Message("Подготавливаем карту РПСР…");
            yield return null;
            Try(()=>{
                OpenDocument(work.Result,true,false);
                draft=null;
                map.chart=Pictures.Capture(view,world,true);
                map.automaticChart=true;
                map.stale=false;
                Message($"Карта создана • Деревьев {map.trees.Count}   /   Объектов {map.objects.Count}   •   Сохраните изменения");
            });
        }

        void RecipePanel()
        {
            Box(124,32,1192,814,Face.Frame);
            Box(124,32,1192,72,Face.Caption);
            Luna.Symbol(panel,Emblem.Landscape,-552,382,44);
            PanelUI.ShadowText(TextAt("Создание карты с помощью ИИ",208,35,1040,66,29,Luna.Paper,true));

            Box(160,134,1120,570);
            TextAt("1. Подготовьте описание",198,154,670,44,23,Accent,true);
            TextAt("Прикрепите инструкцию в DeepSeek и опишите местность.\nПопросите вернуть одну карту размером от 100 до 800 м по каждой стороне.",
                198,202,664,72,18);
            Button("Сохранить инструкцию",898,184,344,60,()=>SaveRecipeText(true));
            TextAt("2. Скопируйте ответ целиком",198,296,670,44,23,Accent,true);
            Button("Вставить из буфера обмена     Ctrl+V",198,354,666,58,PasteRecipe,Active,19);
            Button("Загрузить JSON",898,354,344,58,LoadRecipe);
            Box(198,438,1044,222,Face.Field);
            if(recipeError!=null)
            {
                TextAt("Исправьте описание",224,454,640,40,22,Luna.Warning,true);
                TextAt(recipeError,224,502,972,66,18);
                Button("Скопировать ошибку для DeepSeek",224,582,410,52,()=>{
                    GUIUtility.systemCopyBuffer="Исправь описание карты и верни полный JSON. Ошибка редактора — "+recipeError;
                    Message("Сообщение скопировано. Отправьте его в тот же чат.");
                });
            }
            else if(recipe==null)
            {
                TextAt("Здесь появятся параметры карты",224,478,992,54,23,Luna.Muted,true,true);
                TextAt("Подойдёт JSON или ответ с пояснениями вокруг блока кода.\nГенерация выполняется на этом компьютере.",224,536,992,72,18,Luna.Muted,false,true);
            }
            else
            {
                TextAt(recipe.name,224,454,720,44,23,Accent,true);
                TextAt($"{recipe.width} × {recipe.length} м    •    Seed {recipe.seed}",943,454,272,44,18,Luna.Muted,true,true);
                TextAt($"Озёра   {recipe.lakes.Count}       Дороги   {recipe.roads.Count}       Дома в деревнях   {recipe.villages.Sum(v=>v.houses)}       Плотность леса   {recipe.density*100:0} %\n"+
                    $"{Media.Skies[recipe.weather.sky]}     •     Телефон   {recipe.minute/60:00}:{recipe.minute%60:00}     •     Заряд   {recipe.charge} %",
                    224,500,968,76,19);
                TextAt("Сохраните исходный JSON, если хотите изменить его в DeepSeek.",224,582,656,50,17,Luna.Muted);
                Button("Сохранить JSON",902,582,312,50,()=>SaveRecipeText(false));
            }
            Button("Назад",160,746,270,66,BackFromRecipe);
            if(recipe!=null && recipeError==null)
                Button("Сгенерировать карту",898,746,382,66,GenerateRecipe,Face.Go,21);
            else TextAt("Вставьте ответ, чтобы продолжить",818,746,462,66,19,Luna.Muted,false,true);
        }
    }
}
