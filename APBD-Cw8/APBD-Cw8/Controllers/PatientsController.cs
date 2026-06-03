using APBD_Cw8.DTO;
using APBD_Cw8.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace APBD_Cw8.Controllers;

[ApiController]
[Route("api/patients")]
public class PatientsController : ControllerBase
{
    private readonly HospitalDbContext _context;

    public PatientsController(HospitalDbContext context)
    {
        _context = context;
    }
    
    
    [HttpGet]
public async Task<IActionResult> GetPatients(
    [FromQuery] string? search)
{
    var query = _context.Patients
        .Include(p => p.Admissions)
            .ThenInclude(a => a.Ward)
        .Include(p => p.BedAssignments)
            .ThenInclude(ba => ba.Bed)
                .ThenInclude(b => b.BedType)
        .Include(p => p.BedAssignments)
            .ThenInclude(ba => ba.Bed)
                .ThenInclude(b => b.Room)
                    .ThenInclude(r => r.Ward)
        .AsQueryable();

    if (!string.IsNullOrWhiteSpace(search))
    {
        query = query.Where(p =>
            EF.Functions.Like(p.FirstName, $"%{search}%") ||
            EF.Functions.Like(p.LastName, $"%{search}%"));
    }

    var patients = await query
        .Select(p => new
        {
            pesel = p.Pesel,
            firstName = p.FirstName,
            lastName = p.LastName,
            age = p.Age,
            sex = p.Sex ? "Male" : "Female",  //był clash bo w sql był bool, a w GET np 'Male'

            admissions = p.Admissions.Select(a => new
            {
                id = a.Id,
                admissionDate = a.AdmissionDate,
                dischargeDate = a.DischargeDate,

                ward = new
                {
                    id = a.Ward.Id,
                    name = a.Ward.Name,
                    description = a.Ward.Description
                }
            }),

            bedAssignments = p.BedAssignments.Select(ba => new
            {
                id = ba.Id,
                from = ba.From,
                to = ba.To,

                bed = new
                {
                    id = ba.Bed.Id,

                    bedType = new
                    {
                        id = ba.Bed.BedType.Id,
                        name = ba.Bed.BedType.Name,
                        description = ba.Bed.BedType.Description
                    },

                    room = new
                    {
                        id = ba.Bed.Room.Id,
                        hasTv = ba.Bed.Room.HasTv,

                        ward = new
                        {
                            id = ba.Bed.Room.Ward.Id,
                            name = ba.Bed.Room.Ward.Name,
                            description = ba.Bed.Room.Ward.Description
                        }
                    }
                }
            })
        })
        .ToListAsync();

    return Ok(patients);
}

[HttpPost("{pesel}/bedassignments")]
public async Task<IActionResult> CreateBedAssignment(
    string pesel,
    CreateBedAssignmentDto request)
{
    var patient = await _context.Patients
        .FirstOrDefaultAsync(p => p.Pesel == pesel);
    if (patient == null)
        return NotFound("Patient not found.");
 
    
    var ward = await _context.Wards
        .FirstOrDefaultAsync(w => w.Name == request.Ward);
    if (ward == null)
        return NotFound("Ward not found.");

    
    var bedType = await _context.BedTypes
        .FirstOrDefaultAsync(bt => bt.Name == request.BedType);
    if (bedType == null)
        return NotFound("Bed type not found.");

    //kandytujące łóżko (ward + bed type)
    var candidateBeds = await _context.Beds
        .Include(b => b.Room)
        .Where(b => b.BedTypeId == bedType.Id &&
                    b.Room.WardId == ward.Id)
        .ToListAsync();

    if (!candidateBeds.Any())
        return NotFound("This type of bed doesn't exist in the specified ward.");

    
    Bed? availableBed = null;

    foreach (var bed in candidateBeds)
    {
        var isOccupied = await _context.BedAssignments
            .AnyAsync(ba =>
                ba.BedId == bed.Id &&
                ba.From < (request.To ?? DateTime.MaxValue) &&
                (ba.To ?? DateTime.MaxValue) > request.From);

        if (!isOccupied)
        {
            availableBed = bed;
            break;
        }
    }

    if (availableBed == null)
        return NotFound("No bed is available for the specified time period.");
    //Nie ma dostępnego łóżka we wskazanym okresie czasowym
    //ale errors są raczej po angielsku wiec info zostawiam po angielsku*

    
    var assignment = new BedAssignment
    {
        PatientPesel = patient.Pesel,
        BedId = availableBed.Id,
        From = request.From,
        To = request.To
    };

    _context.BedAssignments.Add(assignment);
    await _context.SaveChangesAsync();

    
    return Created("", new
    {
        assignment.Id,
        assignment.PatientPesel,
        assignment.BedId,
        assignment.From,
        assignment.To
    });
}
}