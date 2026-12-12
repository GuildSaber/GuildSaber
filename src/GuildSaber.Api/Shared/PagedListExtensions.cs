using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Api.Shared;

public static class PagedListExtensions
{
    public static async Task<PagedList<T>> ToPagedListAsync<T>(
        this IQueryable<T> query, int page, int pageSize, CancellationToken token = default)
    {
        var totalCount = await query.CountAsync(token);
        var offset = (page - 1L) * pageSize;
        if (offset >= totalCount)
            return new PagedList<T>([], page, pageSize, totalCount);

        var data = await query.Skip((int)offset).Take(pageSize).ToArrayAsync(token);

        return new PagedList<T>(data, page, pageSize, totalCount);
    }
}