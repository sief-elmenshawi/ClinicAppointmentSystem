namespace Clinic.Application.Common;

public static class PaginationHelper
{
    public static (int PageNumber, int PageSize) Normalize(
        int pageNumber, int pageSize, int defaultSize = 20, int maxSize = 100)
    {
        var page = pageNumber <= 0 ? 1 : pageNumber;
        var size = pageSize <= 0 ? defaultSize : Math.Min(pageSize, maxSize);
        return (page, size);
    }
}
