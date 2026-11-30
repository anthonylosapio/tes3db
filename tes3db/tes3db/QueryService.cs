namespace tes3db;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using static tes3db.Models;
using static tes3db.QueryObject;

public interface IQueryService
{
 Task<object> BuildQueryAsync(string table, QueryObject qo, CancellationToken ct = default);
}
public class QueryService(ICatalogRepository repo) : IQueryService
{
    public async Task<object> BuildQueryAsync(string tableName, QueryObject qo, CancellationToken ct = default)
    {

        var tables = await repo.GetStringListAsync(SqlQueries.table_name_query, ct);

        var table = tables.FirstOrDefault(t => string.Equals(t, tableName, StringComparison.OrdinalIgnoreCase));
        if (table is null)
            throw new ArgumentException("Table not found");   // or the UnknownTableException from earlier


        string[] clauses = BuildClauses(qo.Selections, table);

        string whereClause = await BuildWhereClause(table, qo.Filters, ct);

        //SELECT * FROM tableName WHERE (filters) ORDER BY (selections) LIMIT (limit) OFFSET (offset)
        //var queryBuilder = new QueryBuilder(table, qo);
        //var query = queryBuilder.BuildQuery();
        //var parameters = queryBuilder.GetParameters();
        //var result = await repo.QueryToDictionaryAsync(query, parameters, ct);

        string query = $"SELECT {clauses[0]} FROM {table} {whereClause} {clauses[1]}";
        Debug.WriteLine(query);
        return query;
    }

    private string[] BuildClauses(SelectionObject selections, string table) { 

        if(selections.Sort is null) return new string[] { "SELECT *", "ORDER BY name DESC LIMIT 10" };

        string[] clauses = new string[2];
        string selects = "*";
        string orderByColumn = "name";
        string orderByDirection = (selections.Order == "DESC") ? "DESC" : "ASC";
        string limitClause = "LIMIT 10";

        if (int.TryParse(selections.Limit, NumberStyles.None, CultureInfo.InvariantCulture, out int value))
        {
            limitClause = $"LIMIT {value}";
        }

        switch (table)
        {
            case "alchemy":
            case "ingredient":
            case "miscitem":
                orderByColumn = ConstantsObject.MISCITEM_SORTBY.Contains(selections.Sort) ? selections.Sort : "name";
                selects = $"ROW_NUMBER() OVER (ORDER BY {orderByColumn} {orderByDirection}) AS '#', name, id, {orderByColumn}, expansion";
                break;
            case "apparatus":
                orderByColumn = ConstantsObject.APPARATUS_SORTBY.Contains(selections.Sort) ? selections.Sort : "name";
                selects = $"ROW_NUMBER() OVER (ORDER BY {orderByColumn} {orderByDirection}) AS '#', name, id, {orderByColumn}, apparatus_type, expansion";
                break;
            case "lockpick":
            case "probe":
            case "repairitem":
                orderByColumn = ConstantsObject.TOOL_SORTBY.Contains(selections.Sort) ? selections.Sort : "name";
                selects = $"ROW_NUMBER() OVER (ORDER BY {orderByColumn} {orderByDirection}) AS '#', name, id, {orderByColumn}, expansion";
                break;
            case "armor":
                orderByColumn = ConstantsObject.ARMOR_SORTBY.Contains(selections.Sort) ? selections.Sort : "name";
                selects = $"ROW_NUMBER() OVER (ORDER BY {orderByColumn} {orderByDirection}) AS '#', name, id, {orderByColumn}, armor_type, expansion";
                break;
            case "book":
                orderByColumn = ConstantsObject.ITEM_SORTBY.Contains(selections.Sort) ? selections.Sort : "name";
                selects = $"ROW_NUMBER() OVER (ORDER BY {orderByColumn} {orderByDirection}) AS '#', name, id, {orderByColumn}, book_type, expansion";
                break;
            case "class":
                orderByColumn = ConstantsObject.CLASS_SORTBY.Contains(selections.Sort) ? selections.Sort : "name";
                selects = $"ROW_NUMBER() OVER (ORDER BY {orderByColumn} {orderByDirection}) AS '#', name, id, {orderByColumn}, specialization, expansion";
                break;
            case "clothing":
                orderByColumn = ConstantsObject.ITEM_SORTBY.Contains(selections.Sort) ? selections.Sort : "name";
                selects = $"ROW_NUMBER() OVER (ORDER BY {orderByColumn} {orderByDirection}) AS '#', name, id, {orderByColumn}, clothing_type, expansion";
                break;
            case "creature":
                orderByColumn = ConstantsObject.CREATURE_SORTBY.Contains(selections.Sort) ? selections.Sort : "name";
                selects = $"ROW_NUMBER() OVER (ORDER BY {orderByColumn} {orderByDirection}) AS '#', name, id, {orderByColumn}, creature_type, expansion";
                break;
            case "faction":
                orderByColumn = ConstantsObject.FACTION_SORTBY.Contains(selections.Sort) ? selections.Sort : "name";
                selects = $"ROW_NUMBER() OVER (ORDER BY {orderByColumn} {orderByDirection}) AS '#', name, id, {orderByColumn}, favored_attribute1, favored_attribute2, expansion";
                break;
            case "magiceffect":
                orderByColumn = ConstantsObject.MAGICEFFECT_SORTBY.Contains(selections.Sort) ? selections.Sort : "name";
                selects = $"ROW_NUMBER() OVER (ORDER BY {orderByColumn} {orderByDirection}) AS '#', id AS 'name', id, {orderByColumn}, school, expansion";
                break;
            case "npc":
                orderByColumn = ConstantsObject.SORTBY.Contains(selections.Sort) ? selections.Sort : "name";
                selects = $"ROW_NUMBER() OVER (ORDER BY {orderByColumn} {orderByDirection}) AS '#', name, id, {orderByColumn}, class, faction, race, class_id, faction_id, race_id, gender, location, expansion";
                break;
            case "race":
                orderByColumn = ConstantsObject.RACE_SORTBY.Contains(selections.Sort) ? selections.Sort : "name";
                selects = $"ROW_NUMBER() OVER (ORDER BY {orderByColumn} {orderByDirection}) AS '#', name, id, {orderByColumn}, expansion";
                break;
            case "spell":
                orderByColumn = ConstantsObject.SPELL_SORTBY.Contains(selections.Sort) ? selections.Sort : "name";
                selects = $"ROW_NUMBER() OVER (ORDER BY {orderByColumn} {orderByDirection}) AS '#', name, id, {orderByColumn}, spell_type, expansion";
                break;
            case "weapon":
                orderByColumn = ConstantsObject.WEAPON_SORTBY.Contains(selections.Sort) ? selections.Sort : "name";
                selects = $"ROW_NUMBER() OVER (ORDER BY {orderByColumn} {orderByDirection}) AS '#', name, id, {orderByColumn}, weapon_type, expansion";
                break;
        }

        clauses[0] = selects;
        clauses[1] = $"ORDER BY {orderByColumn} {orderByDirection} {limitClause}";
        return clauses;
    }

    private async Task<string> BuildWhereClause(string table, FilterObject filters, CancellationToken ct = default)
    {
        if (filters is null) return "WHERE 1=1";

        var conditions = new List<string>();

        conditions.Add(" 1=1 ");

        IReadOnlyList<string> allowedRace = await repo.GetStringListAsync(SqlQueries.race_list_query, ct);
        IReadOnlyList<string> allowedFaction = await repo.GetStringListAsync(SqlQueries.faction_list_query, ct);
        IReadOnlyList<string> allowedClass = await repo.GetStringListAsync(SqlQueries.class_list_query, ct);
        IReadOnlyList<string> allowedLocation = await repo.GetStringListAsync(SqlQueries.location_flat_query, ct);
        IReadOnlyList<string> allowedEffect = await repo.GetStringListAsync(SqlQueries.magic_effect_list_query, ct);


        switch (table)
        {
            case "npc":
                //interfaceObject.Filters.MagicEffect = await repo.GetStringListAsync(SqlQueries.magic_effect_list_query, ct);

                AddCondition(conditions, "race", filters.Races?.ToList(), allowedRace);
                AddCondition(conditions, "class", filters.Classes?.ToList(), allowedClass);
                AddCondition(conditions, "faction", filters.Factions?.ToList(), allowedFaction);
                AddCondition(conditions, "gender", filters.Genders?.ToList(), ConstantsObject.GENDERS);
                AddCondition(conditions, "location", filters.Locations?.ToList(), allowedLocation);
                AddLikeAnyCondition(conditions, "services", filters.Services?.ToList(), ConstantsObject.SERVICES);
                break;

            case "alchemy":
                AddJsonPropertyValueInCondition(conditions, "effects", "skill", filters.Skills?.ToList(), ConstantsObject.SKILLS);
                AddJsonPropertyValueInCondition(conditions, "effects", "attribute", filters.Attributes?.ToList(), ConstantsObject.ATTRIBUTES);
                AddJsonPropertyValueInCondition(conditions, "effects", "magic_effect", filters.MagicEffect?.ToList(), allowedEffect);
                break;

            case "apparatus":
                AddCondition(conditions, "apparatus_type", filters.ApparatusType?.ToList(), ConstantsObject.APPARATUS_TYPE);
                break;


            case "armor":
                AddCondition(conditions, "armor_type", filters.ArmorType?.ToList(), ConstantsObject.ARMOR_TYPE);
                break;

            case "dialogueinfo":
                AddCondition(conditions, "speaker_race", filters.Races?.ToList(), allowedRace);
                AddCondition(conditions, "speaker_class", filters.Classes?.ToList(), allowedClass);
                AddCondition(conditions, "speaker_faction", filters.Factions?.ToList(), allowedFaction);
                AddCondition(conditions, "speaker_sex", filters.Genders?.ToList(), ConstantsObject.GENDERS);
                break;


            case "class":
                AddCondition(conditions, "specialization", filters.Specialization?.ToList(), ConstantsObject.SPECIALIZATION);
                AddCondition(conditions, "attribute1", filters.Attributes?.ToList(), ConstantsObject.ATTRIBUTES);
                AddCondition(conditions, "attribute2", filters.Attributes?.ToList(), ConstantsObject.ATTRIBUTES);
//                AddAnyInAnyColumn(conditions, ClassSkillColumns, filters.Skills?.ToList(), ConstantsObject.SKILLS, nameof(filters.Skills));
                AddFlagCondition(conditions, "data_flags", filters.IsPlayable?.ToList(), ConstantsObject.PLAYABLE_FLAG, "PLAYABLE");
                break;

                //case "race":
                //    AddFlag(conditions, "data_flags", filters.IsPlayable, _allowed.IsPlayable, "PLAYABLE", nameof(filters.IsPlayable));
                //    AddFlag(conditions, "data_flags", filters.IsBeastRace, _allowed.IsBeastRace, "BEAST_RACE", nameof(filters.IsBeastRace));
                //    break;

                //case "faction":
                //    AddNotIn(conditions, "favored_attribute1", filters.Attributes, _allowed.Attributes, nameof(filters.Attributes));
                //    AddNotIn(conditions, "favored_attribute2", filters.Attributes, _allowed.Attributes, nameof(filters.Attributes));
                //    break;

                //case "skill":
                //    AddNotIn(conditions, "specialization", filters.Specialization, _allowed.Specialization, nameof(filters.Specialization));
                //    break;

                //case "clothing":
                //    AddNotIn(conditions, "clothing_type", filters.ClothingType, _allowed.ClothingType, nameof(filters.ClothingType));
                //    break;

                //case "weapon":
                //    AddNotIn(conditions, "weapon_type", filters.WeaponType, _allowed.WeaponType, nameof(filters.WeaponType));
                //    break;

                //case "creature":
                //    AddNotIn(conditions, "creature_type", filters.CreatureType, _allowed.CreatureType, nameof(filters.CreatureType));
                //    AddLikeAnyChecked(conditions, "services", filters.Services, _allowed.Services, nameof(filters.Services));
                //    break;

                //case "spell":
                //    AddNotIn(conditions, "spell_type", filters.SpellType, _allowed.SpellType, nameof(filters.SpellType));
                //    AddJsonFieldAnyChecked(conditions, "effects", "skill", filters.Skills, _allowed.Skills, nameof(filters.Skills));
                //    AddJsonFieldAnyChecked(conditions, "effects", "attribute", filters.Attributes, _allowed.Attributes, nameof(filters.Attributes));
                //    AddJsonEffectAnyChecked(conditions, "effects", filters.MagicEffect, _allowed.MagicEffect, nameof(filters.MagicEffect));
                //    break;

                //case "magiceffect":
                //    AddNotIn(conditions, "school", filters.MagicSchool, _allowed.MagicSchool, nameof(filters.MagicSchool));
                //    break;

                //case "ingredient":
                //    AddJsonArrayAnyChecked(conditions, "skills", filters.Skills, _allowed.Skills, nameof(filters.Skills));
                //    AddJsonArrayAnyChecked(conditions, "attributes", filters.Attributes, _allowed.Attributes, nameof(filters.Attributes));
                //    AddJsonEffectAnyChecked(conditions, "effects", filters.MagicEffect, _allowed.MagicEffect, nameof(filters.MagicEffect));
                //    break;
        }

        IReadOnlyList<string> allowedExpansion = await repo.GetStringListAsync(SqlQueries.expansion_list_query, ct);
        AddCondition(conditions, "expansion", filters.Expansions?.ToList(), allowedExpansion);

        return $"WHERE {string.Join(" AND ", conditions)}";
    }

    private void AddCondition(List<string> conditions, string columnName, List<string>? values, IReadOnlyList<string> allowedValues)
    {
        if (values is null || values.Count == 0) return;
        var validValues = values.Where(v => allowedValues.Contains(v)).ToList();
        if (validValues.Count == 0) return;
        var formattedValues = validValues.Select(v => $"'{v}'");
        conditions.Add($"{columnName} IN ({string.Join(", ", formattedValues)}) ");
    }

    private void AddLikeAnyCondition(List<string> conditions, string columnName, List<string>? values, IReadOnlyList<string> allowedValues)
    {
        if (values is null || values.Count == 0) return;
        var validValues = values.Where(v => allowedValues.Contains(v)).ToList();
        if (validValues.Count == 0) return;
        var likeConditions = validValues.Select(v => $"{columnName} LIKE '%{v}%'");
        conditions.Add($"({string.Join(" OR ", likeConditions)}) ");
    }

    private void AddJsonPropertyValueInCondition(List<string> conditions, string jsonColumnName, string propertyName, List<string>? values, IReadOnlyList<string> allowedValues)
    {
        if (values is null || values.Count == 0) return;
        var validValues = values.Where(v => allowedValues.Contains(v)).ToList();
        if (validValues.Count == 0) return;
        var formattedValues = validValues.Select(v => $"'{v}'");

        string condition = $"EXISTS (SELECT 1 FROM json_each({jsonColumnName}) AS x WHERE json_extract(x.value, '$.{propertyName}') IN ({string.Join(", ", formattedValues)}) )";

        conditions.Add(condition);
    }

    private void AddFlagCondition(List<string> conditions, string columnName, List<string>? values, IReadOnlyList<string> allowedValues, string match)
    {
        if (values is null || values.Count == 0) return;
        var validValues = values.Where(v => allowedValues.Contains(v)).ToList();
        if (validValues.Count == 0) return;

        //both values selected - ignore and generate no condition
        if (validValues.Count == 2) return;

        //only matching value selected - require matching condition
        if(validValues.Count == 1 && validValues.Contains(match))
        {
            conditions.Add($"{columnName} LIKE '%{match}%'");
        }

        //only non-matching value selected 
        if (validValues.Count == 1 && !validValues.Contains(match))
        {
            conditions.Add($"{columnName} NOT LIKE '%{match}%'");
        }
    }

}

