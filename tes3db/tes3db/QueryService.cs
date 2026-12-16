namespace tes3db;

using Microsoft.Extensions.Logging;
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
public class QueryService(ICatalogRepository repo, ILogger<QueryService> logger) : IQueryService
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
        

        string query = $"SELECT {clauses[0]} FROM {table} {whereClause} {clauses[1]}";
        logger.LogInformation($"Query: {query}");
        var parameters = new List<CatalogRepository.QueryParameter>();
        var data = await repo.QueryToDictionaryAsync(query, parameters, ct);

        var result = new
        {
            type = table,
            data = data
        };

        return result;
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
                AddLikeAnyCondition(conditions, "services", filters.Services?.ToList(), ConstantsObject.SERVICES);
                AddFlagCondition(conditions, "data_flags", filters.IsPlayable?.ToList(), ConstantsObject.PLAYABLE_FLAG, "PLAYABLE");
                break;

            case "clothing":
                AddCondition(conditions, "clothing_type", filters.ClothingType?.ToList(), ConstantsObject.CLOTHING_TYPE);
                break;

            case "creature":
                AddCondition(conditions, "creature_type", filters.CreatureType?.ToList(), ConstantsObject.CREATURE_TYPE);
                AddLikeAnyCondition(conditions, "services", filters.Services?.ToList(), ConstantsObject.SERVICES);
                break;

            case "faction":
                AddMultiColCondition(conditions, ConstantsObject.FactionAttributeCols, filters.Attributes?.ToList(), ConstantsObject.ATTRIBUTES);
                break;

            case "ingredient":
                AddJsonPropertyValueInCondition(conditions, "effects", "skill", filters.Skills?.ToList(), ConstantsObject.SKILLS);
                AddJsonPropertyValueInCondition(conditions, "effects", "attribute", filters.Attributes?.ToList(), ConstantsObject.ATTRIBUTES);
                AddJsonPropertyValueInCondition(conditions, "effects", "magic_effect", filters.MagicEffect?.ToList(), allowedEffect);
                break;

            case "magiceffect":
                AddCondition(conditions, "school", filters.MagicSchool?.ToList(), ConstantsObject.MAGIC_SCHOOL);
                break;

            case "race":
                AddFlagCondition(conditions, "data_flags", filters.IsPlayable?.ToList(), ConstantsObject.PLAYABLE_FLAG, "PLAYABLE");
                AddFlagCondition(conditions, "data_flags", filters.IsBeastRace?.ToList(), ConstantsObject.BEAST_RACE_FLAG, "BEAST_RACE");
                break;

            case "spell":
                AddCondition(conditions, "spell_type", filters.SpellType?.ToList(), ConstantsObject.SPELL_TYPE);
                AddJsonPropertyValueInCondition(conditions, "effects", "skill", filters.Skills?.ToList(), ConstantsObject.SKILLS);
                AddJsonPropertyValueInCondition(conditions, "effects", "attribute", filters.Attributes?.ToList(), ConstantsObject.ATTRIBUTES);
                AddJsonPropertyValueInCondition(conditions, "effects", "magic_effect", filters.MagicEffect?.ToList(), allowedEffect);
                break;

            case "weapon":
                AddCondition(conditions, "weapon_type", filters.WeaponType?.ToList(), ConstantsObject.WEAPON_TYPE);
                break;
        }

        IReadOnlyList<string> allowedExpansion = await repo.GetStringListAsync(SqlQueries.expansion_list_query, ct);
        AddCondition(conditions, "expansion", filters.Expansions?.ToList(), allowedExpansion);

        return $"WHERE {string.Join(" AND ", conditions)}";
    }

    private void AddCondition(List<string> conditions, string columnName, List<string>? values, IReadOnlyList<string> allowedValues)
    {
        if (values is null || values.Count == 0) return;
        var validValues = values.Where(v => allowedValues.Contains(v)).ToList();
        if (validValues.Count == 0 || validValues.Count == allowedValues.Count) return;
        var formattedValues = validValues.Select(v => $"'{v.Replace("'", "''")}'");
        conditions.Add($"{columnName} IN ({string.Join(", ", formattedValues)}) ");
    }

    private void AddMultiColCondition(List<string> conditions, List<string> columnNames, List<string>? values, IReadOnlyList<string> allowedValues)
    {
        if (values is null || values.Count == 0) return;
        var validValues = values.Where(v => allowedValues.Contains(v)).ToList();
        if (validValues.Count == 0) return;
        var formattedValues = validValues.Select(v => $"'{v}'");
        var condition = "";
        int count = 0;
        foreach(var col in columnNames)
        {
            if (count > 0) condition += $" OR ";
            condition += $"{col} IN ({string.Join(", ", formattedValues)}) ";
            count++;
        }
        conditions.Add(condition);
    }

    private void AddLikeAnyCondition(List<string> conditions, string columnName, List<string>? values, IReadOnlyList<string> allowedValues)
    {
        if (values is null || values.Count == 0) return;
        var validValues = values.Where(v => allowedValues.Contains(v)).ToList();
        if (validValues.Count == 0 || validValues.Count == allowedValues.Count) return;
        var likeConditions = validValues.Select(v => $"{columnName} LIKE '%{v.Replace("'", "''")}%'");
        conditions.Add($"({string.Join(" OR ", likeConditions)}) ");
    }

    private void AddJsonPropertyValueInCondition(List<string> conditions, string jsonColumnName, string propertyName, List<string>? values, IReadOnlyList<string> allowedValues)
    {
        if (values is null || values.Count == 0) return;
        var validValues = values.Where(v => allowedValues.Contains(v)).ToList();
        if (validValues.Count == 0) return;
        if(validValues.Contains("None") && validValues.Count == 1)
        {
            conditions.Add($"json_extract({jsonColumnName}, '$.{propertyName}') IS NULL");
            return;
        }
        else if (validValues.Contains("None") && validValues.Count > 1)
        {
            validValues.Remove("None");
            conditions.Add($"(json_extract({jsonColumnName}, '$.{propertyName}') IS NULL OR json_extract({jsonColumnName}, '$.{propertyName}') IN ({string.Join(", ", validValues.Select(v => $"'{v.Replace("'", "''")}'"))}))");
            return;
        }
        var formattedValues = validValues.Select(v => $"'{v.Replace("'", "''")}'");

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

