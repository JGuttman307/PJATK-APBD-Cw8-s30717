namespace APBD_Cw8;
using Microsoft.EntityFrameworkCore;

public class DatabaseContext(DbContextOptions opt) : DbContext(opt)
{
}