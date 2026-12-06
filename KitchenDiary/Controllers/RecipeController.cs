using Microsoft.EntityFrameworkCore;
using KitchenDiary.Data;
using KitchenDiary.Models;
using Microsoft.AspNetCore.Mvc;
/* SelectList kullanmak için eklendi */
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting; // IWebHostEnvironment için eklendi
using System.IO;

namespace KitchenDiary.Controllers
{
    public class RecipeController : Controller
    {
        private readonly AppDbContext _context;
        private readonly IWebHostEnvironment _webHostEnvironment; // 1. Ortam servisi tanımlandı

        // 2. Constructor içine eklendi (Dependency Injection)
        public RecipeController(AppDbContext context, IWebHostEnvironment webHostEnvironment)
        {
            _context = context;
            _webHostEnvironment = webHostEnvironment;
        }

        // Oturumdaki aktif kullanıcı adını okur
        private string? CurrentUser => HttpContext.Session.GetString("Username");

        // /Recipe veya /Recipe/Index
        // Kayıt olmayan ziyaretçiler de dahil onaylanmış tarifleri listeler
        public IActionResult Index(string? search)
        {
            ViewBag.Search = search;

            var query = _context.Recipes
                .Where(r => r.IsApproved)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(r =>
                    r.Title.ToLower().Contains(term) ||
                    r.Description.ToLower().Contains(term));
            }

            var recipes = query.ToList();
            return View(recipes);
        }

        // /Recipe/MyRecipes
        // Giriş yapmış kullanıcının kendi eklediği tarifleri listeler
        public IActionResult MyRecipes()
        {
            if (string.IsNullOrEmpty(CurrentUser))
            {
                return RedirectToAction("Login", "Account");
            }

            var myRecipes = _context.Recipes
                .Where(r => r.OwnerUsername == CurrentUser)
                .ToList();

            ViewBag.CurrentUser = CurrentUser;
            return View(myRecipes);
        }

        // /Recipe/Details/3
        public IActionResult Details(int id)
        {
            var recipe = _context.Recipes
                .Include(r => r.Category)
                .Include(r => r.Ingredients)
                .Include(r => r.Steps)
                .FirstOrDefault(r => r.Id == id);

            if (recipe == null)
            {
                return NotFound();
            }

            return View(recipe);
        }

        /* GET: /Recipe/Create
        Formu BOŞ olarak gösterir.
        */
        [HttpGet]
        public IActionResult Create()
        {
            // Giriş yapmamış kullanıcı doğrudan tarif ekleyemesin
            if (string.IsNullOrEmpty(CurrentUser))
            {
                return RedirectToAction("Login", "Account");
            }

            // Açılır liste için: "Id" arka planda gönderilen değer, "Name" ekranda görünen yazı.
            // Kategori ismini Tarifte tutmadığımız için
            ViewBag.Categories = new SelectList(_context.Categories, "Id", "Name");

            // Form boş bir ViewModel nesnesine bağlanır.
            return View(new RecipeCreateViewModel());
        }

        // POST: /Recipe/Create
        // Form gönderilince çalışır: ViewModel'i Recipe'ye çevirip veritabanına kaydeder.
        // Malzemeler ve adımlar formdan tek metin olarak gelir; satırlara bölüp
        // Ingredient ve RecipeStep nesnelerine çeviriyoruz.
        [HttpPost]
        public IActionResult Create(RecipeCreateViewModel model)
        {
            if (string.IsNullOrEmpty(CurrentUser))
            {
                return RedirectToAction("Login", "Account");
            }

            if (!ModelState.IsValid)
            {
                ViewBag.Categories = new SelectList(_context.Categories, "Id", "Name");
                return View(model);
            }

            try
            {
                string imageUrl = "";

                // Kullanıcı özel bir görsel yüklediyse:
                if (model.ImageFile != null && model.ImageFile.Length > 0)
                {
                    // IWebHostEnvironment kullanarak wwwroot yolunu güvenle alıyoruz
                    string uploadsFolder = Path.Combine(_webHostEnvironment.WebRootPath, "images", "recipes");

                    if (!Directory.Exists(uploadsFolder))
                    {
                        Directory.CreateDirectory(uploadsFolder);
                    }

                    string uniqueFileName = Guid.NewGuid().ToString() + "_" + Path.GetFileName(model.ImageFile.FileName);
                    string filePath = Path.Combine(uploadsFolder, uniqueFileName);

                    using (var fileStream = new FileStream(filePath, FileMode.Create))
                    {
                        model.ImageFile.CopyTo(fileStream);
                    }

                    imageUrl = "/images/recipes/" + uniqueFileName;
                }
                else
                {
                    // Görsel yüklemediyse mevcut kategori görselini al
                    imageUrl = _context.Categories.Find(model.CategoryId)?.ImageUrl ?? "";
                }

                var recipe = new Recipe
                {
                    Title = model.Title,
                    Description = model.Description,
                    PrepTime = model.PrepTime ?? 0,
                    CookTime = model.CookTime ?? 0,
                    Servings = model.Servings ?? 1,
                    CategoryId = model.CategoryId ?? 0,
                    Rating = 0,
                    ImageUrl = imageUrl,
                    OwnerUsername = CurrentUser, // Tarifi ekleyen kullanıcı kaydedilir
                    IsApproved = true, // Şimdilik onaylanmış olarak kaydedilir
                    Ingredients = model.IngredientsText
                        .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                        .Select(m => new Ingredient { Text = m.Trim() })
                        .ToList(),
                    Steps = model.StepsText
                        .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                        .Select((m, i) => new RecipeStep { StepNumber = i + 1, Text = m.Trim() })
                        .ToList()
                };

                _context.Recipes.Add(recipe);
                _context.SaveChanges();

                return RedirectToAction("MyRecipes");
            }
            catch (Exception ex)
            {
                ViewBag.Categories = new SelectList(_context.Categories, "Id", "Name");
                ModelState.AddModelError("", "Resim kaydedilirken hata oluştu: " + ex.Message);
                return View(model);
            }
        }

        // GET: /Recipe/Edit/3
        // Yalnızca tarifin sahibi kendi tarifini düzenleyebilir
        [HttpGet]
        public IActionResult Edit(int id)
        {
            if (string.IsNullOrEmpty(CurrentUser))
            {
                return RedirectToAction("Login", "Account");
            }

            var recipe = _context.Recipes
                .Include(r => r.Ingredients)
                .Include(r => r.Steps)
                .FirstOrDefault(r => r.Id == id);

            if (recipe == null)
            {
                return NotFound();
            }

            if (recipe.OwnerUsername != CurrentUser)
            {
                return Forbid();
            }

            ViewBag.Categories = new SelectList(_context.Categories, "Id", "Name", recipe.CategoryId);
            ViewBag.IngredientsText = recipe.Ingredients != null
                ? string.Join(Environment.NewLine, recipe.Ingredients.Select(i => i.Text))
                : string.Empty;
            ViewBag.StepsText = recipe.Steps != null
                ? string.Join(Environment.NewLine, recipe.Steps.OrderBy(s => s.StepNumber).Select(s => s.Text))
                : string.Empty;

            return View(recipe);
        }

        // POST: /Recipe/Edit
        // Güncellenen tarif bilgilerini, malzemeleri, adımları ve görseli veritabanına kaydeder
        [HttpPost]
        public IActionResult Edit(Recipe updatedRecipe, string? ingredientsText, string? stepsText, IFormFile? imageFile)
        {
            if (string.IsNullOrEmpty(CurrentUser))
            {
                return RedirectToAction("Login", "Account");
            }

            var recipe = _context.Recipes
                .Include(r => r.Ingredients)
                .Include(r => r.Steps)
                .FirstOrDefault(r => r.Id == updatedRecipe.Id);

            if (recipe == null)
            {
                return NotFound();
            }

            if (recipe.OwnerUsername != CurrentUser)
            {
                return Forbid();
            }

            recipe.Title = updatedRecipe.Title;
            recipe.Description = updatedRecipe.Description;
            recipe.PrepTime = updatedRecipe.PrepTime;
            recipe.CookTime = updatedRecipe.CookTime;
            recipe.Servings = updatedRecipe.Servings;
            recipe.CategoryId = updatedRecipe.CategoryId;

            if (ingredientsText != null)
            {
                _context.Ingredients.RemoveRange(recipe.Ingredients);
                recipe.Ingredients = ingredientsText
                    .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(m => new Ingredient { Text = m.Trim() })
                    .ToList();
            }

            if (stepsText != null)
            {
                _context.RecipeSteps.RemoveRange(recipe.Steps);
                recipe.Steps = stepsText
                    .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select((m, i) => new RecipeStep { StepNumber = i + 1, Text = m.Trim() })
                    .ToList();
            }

            if (!string.IsNullOrWhiteSpace(updatedRecipe.ImageUrl))
            {
                recipe.ImageUrl = updatedRecipe.ImageUrl.Trim();
            }

            if (imageFile != null && imageFile.Length > 0)
            {
                var folderPath = Path.Combine(_webHostEnvironment.WebRootPath, "images", "recipes");
                Directory.CreateDirectory(folderPath);

                var fileName = $"{Guid.NewGuid()}_{Path.GetFileName(imageFile.FileName)}";
                var fullPath = Path.Combine(folderPath, fileName);

                using var stream = new FileStream(fullPath, FileMode.Create);
                imageFile.CopyTo(stream);

                recipe.ImageUrl = $"/images/recipes/{fileName}";
            }

            _context.SaveChanges();
            return RedirectToAction("MyRecipes");
        }

        // /Recipe/Delete/3
        // Yalnızca tarifin sahibi kendi tarifini veritabanından siler
        public IActionResult Delete(int id)
        {
            if (string.IsNullOrEmpty(CurrentUser))
            {
                return RedirectToAction("Login", "Account");
            }

            var recipe = _context.Recipes.Find(id);
            if (recipe != null && recipe.OwnerUsername == CurrentUser)
            {
                _context.Recipes.Remove(recipe);
                _context.SaveChanges();
            }

            return RedirectToAction("MyRecipes");
        }
    }
}