// Copyright (c) Microsoft Corporation. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Serialization;

/// <summary>
/// Tests related to manipulating projects in the model.
/// </summary>
public sealed class Project
{
    /// <summary>
    /// Ensure the model can be used to add projects.
    /// This also validates the API fails correctly when adding invalid projects.
    /// </summary>
    [Fact]
    public void AddProject()
    {
        string projectPath = Path.Join("..", "Folder", "Subfolder", "ProjectFileName.csproj");
        string anotherProjectPath = Path.Join("..", "Folder", "Subfolder", "AnotherProjectFileName.csproj");

        SolutionModel solution = new SolutionModel();
        SolutionFolderModel folder = solution.AddFolder("/Solution Items/");
        SolutionProjectModel project = solution.AddProject(projectPath, projectTypeName: null);
        SolutionProjectModel anotherProject = solution.AddProject(anotherProjectPath, projectTypeName: null);

        Assert.Equal("ProjectFileName", project.ActualDisplayName);
        Assert.Empty(project.Type);

        // Verify error if same project is added again.
        {
            Exception ex = Assert.Throws<SolutionArgumentException>(() => solution.AddProject(projectPath, projectTypeName: null));
            Assert.StartsWith(string.Format(Errors.DuplicateItemRef_Args2, projectPath, "Project"), ex.Message);
        }

        // Verify error if same project is added to folder.
        {
            Exception ex = Assert.Throws<SolutionArgumentException>(() => solution.AddProject(projectPath, projectTypeName: null, folder: folder));
            Assert.StartsWith(string.Format(Errors.DuplicateItemRef_Args2, projectPath, "Project"), ex.Message);
        }

        // Verify error if same project is added with different case..
        {
            string projectPathUpper = projectPath.ToUpperInvariant();
            Exception ex = Assert.Throws<SolutionArgumentException>(() => solution.AddProject(projectPathUpper, projectTypeName: null));
            Assert.StartsWith(string.Format(Errors.DuplicateItemRef_Args2, projectPathUpper, "Project"), ex.Message);
        }

        // Try chaging a path to an existing project.
        {
            Exception ex = Assert.Throws<SolutionArgumentException>(() => anotherProject.FilePath = project.FilePath);
            Assert.StartsWith(string.Format(Errors.DuplicateItemRef_Args2, projectPath, "Project"), ex.Message);
        }
    }

    /// <summary>
    /// Ensures the model can be used to remove projects.
    /// </summary>
    [Fact]
    public async Task RemoveProjectAsync()
    {
        SolutionModel solution = await SolutionSerializers.SlnXml.OpenAsync(SlnAssets.XmlSlnxEverything.Stream, CancellationToken.None);

        string toRemove = Path.Join("src", "CoreMauiApp", "CoreMauiApp.csproj");

        SolutionProjectModel? projectToRemove = solution.FindProject(toRemove);
        Assert.NotNull(projectToRemove);

        Assert.True(solution.RemoveProject(projectToRemove));

        (SolutionModel reserializedSolution, FileContents _) = await SaveAndReopenModelAsync(SolutionSerializers.SlnXml, solution);

        Assert.Null(reserializedSolution.FindProject(toRemove));
    }

    /// <summary>
    /// Ensures the model can be used to move projects to a soluiton folder.
    /// </summary>
    [Fact]
    public async Task MoveProjectAsync()
    {
        SolutionModel solution = await SolutionSerializers.SlnXml.OpenAsync(SlnAssets.XmlSlnxEverything.Stream, CancellationToken.None);

        string toMove = Path.Join("BlazorApp1", "BlazorApp1.csproj");

        SolutionFolderModel? solutionFolder = solution.FindFolder("/SolutionFolder/");

        SolutionProjectModel? projectToMove = solution.FindProject(toMove);
        Assert.NotNull(projectToMove);

        projectToMove.MoveToFolder(solutionFolder);

        (SolutionModel reserializedSolution, FileContents _) = await SaveAndReopenModelAsync(SolutionSerializers.SlnXml, solution);

        SolutionProjectModel? foundProject = reserializedSolution.FindProject(toMove);
        Assert.NotNull(foundProject);
        Assert.NotNull(foundProject.Parent);
        Assert.Equal("/SolutionFolder/", foundProject.Parent.Path);
    }

    /// <summary>
    /// Ensure the default startup project is read correctly.
    /// </summary>
    [Fact]
    public async Task DefaultStartupAsync()
    {
        ResourceStream defaultStartupSolution = SlnAssets.LoadResource("DefaultStartup.slnx");
        SolutionModel solution = await SolutionSerializers.SlnXml.OpenAsync(defaultStartupSolution.Stream, CancellationToken.None);
        SolutionProjectModel firstProject = solution.SolutionProjects[0];
        SolutionItemModel firstItem = solution.SolutionItems[0];
        Assert.Equal("DefaultStartup.csproj", firstProject.FilePath);
        Assert.Equal(firstItem, firstProject);
    }

    /// <summary>
    /// Ensure the DefaultStartup attribute is kept when changes cause the project element to be recreated.
    /// </summary>
    /// <param name="change">The solution change to apply before saving.</param>
    [Theory]
    [InlineData("RenameParentFolder")]
    [InlineData("MoveToRoot")]
    [InlineData("MoveToOtherFolder")]
    [InlineData("AddAndRemoveItems")]
    public async Task DefaultStartupPreservedAsync(string change)
    {
        ResourceStream defaultStartupSolution = SlnAssets.LoadResource("DefaultStartup.slnx");
        SolutionModel solution = await SolutionSerializers.SlnXml.OpenAsync(defaultStartupSolution.Stream, CancellationToken.None);
        SolutionProjectModel startupProject = solution.SolutionProjects[0];

        switch (change)
        {
            case "RenameParentFolder":
                startupProject.Parent!.Name = "RenamedFolder";
                break;
            case "MoveToRoot":
                startupProject.MoveToFolder(null);
                break;
            case "MoveToOtherFolder":
                startupProject.MoveToFolder(solution.FindFolder("/FolderForest/Oak/"));
                break;
            case "AddAndRemoveItems":
                _ = solution.AddProject(Path.Join("NewProject", "NewProject.csproj"));
                _ = solution.AddFolder("/NewFolder/");
                Assert.True(solution.RemoveProject(solution.FindProject(Path.Join("src", "CoreConsole", "CoreConsole.csproj"))!));
                Assert.True(solution.RemoveFolder(solution.FindFolder("/FolderForest/Pine/")!));
                break;
        }

        (SolutionModel reserializedSolution, FileContents fileContents) = await SaveAndReopenModelAsync(SolutionSerializers.SlnXml, solution);

        Assert.Equal("DefaultStartup.csproj", reserializedSolution.SolutionProjects[0].FilePath);

        // The attribute should only be on one project.
        const string defaultStartupAttribute = "DefaultStartup=\"true\"";
        int firstIndex = fileContents.FullString.IndexOf(defaultStartupAttribute, StringComparison.Ordinal);
        Assert.True(firstIndex >= 0);
        Assert.Equal(-1, fileContents.FullString.IndexOf(defaultStartupAttribute, firstIndex + 1, StringComparison.Ordinal));
    }

    /// <summary>
    /// Ensure the DefaultStartup attribute is kept when a new model is created that reuses the serializer extension.
    /// This is how Visual Studio saves the solution.
    /// </summary>
    [Fact]
    public async Task DefaultStartupPreservedInRebuiltModelAsync()
    {
        ResourceStream defaultStartupSolution = SlnAssets.LoadResource("DefaultStartup.slnx");
        SolutionModel original = await SolutionSerializers.SlnXml.OpenAsync(defaultStartupSolution.Stream, CancellationToken.None);

        SolutionModel rebuilt = new SolutionModel()
        {
            StringTable = original.StringTable,
            SerializerExtension = original.SerializerExtension,
        };

        // Recreate the solution the same way, except the startup project is moved to the root.
        foreach (SolutionFolderModel folder in original.SolutionFolders)
        {
            _ = rebuilt.AddFolder(folder.Path);
        }

        foreach (SolutionProjectModel project in original.SolutionProjects)
        {
            SolutionFolderModel? folder = project.FilePath == "DefaultStartup.csproj" || project.Parent is null ? null : rebuilt.FindFolder(project.Parent.Path);
            SolutionProjectModel rebuiltProject = rebuilt.AddProject(project.FilePath, project.Type, folder);
            rebuiltProject.DisplayName = project.DisplayName;
        }

        (SolutionModel reserializedSolution, FileContents fileContents) = await SaveAndReopenModelAsync(SolutionSerializers.SlnXml, rebuilt);

        Assert.Equal("DefaultStartup.csproj", reserializedSolution.SolutionProjects[0].FilePath);
        Assert.Contains("<Project Path=\"DefaultStartup.csproj\" DefaultStartup=\"true\" />", fileContents.FullString);
    }

    /// <summary>
    /// Ensure the DefaultStartup attribute is not added to a project that replaces the startup project.
    /// </summary>
    [Fact]
    public async Task DefaultStartupNotAddedToOtherProjectsAsync()
    {
        ResourceStream defaultStartupSolution = SlnAssets.LoadResource("DefaultStartup.slnx");
        SolutionModel solution = await SolutionSerializers.SlnXml.OpenAsync(defaultStartupSolution.Stream, CancellationToken.None);

        Assert.True(solution.RemoveProject(solution.SolutionProjects[0]));
        _ = solution.AddProject(Path.Join("NewProject", "NewProject.csproj"), folder: solution.FindFolder("/SolutionFolder/"));

        (SolutionModel _, FileContents fileContents) = await SaveAndReopenModelAsync(SolutionSerializers.SlnXml, solution);

        Assert.DoesNotContain("DefaultStartup=", fileContents.FullString);
    }
}
