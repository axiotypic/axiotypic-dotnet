// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Text;

namespace Axiotypic.Statistics.Bayesian.Stan;

/// <summary>
/// A Stan program with its data, in a library that BridgeStan compiled. Several chains can use it at the same time. Dispose
/// it only after they have stopped.
/// </summary>
/// <remarks>
/// The functions are those of <see href="https://github.com/roualdes/bridgestan/blob/v2.9.0/src/bridgestan.h">bridgestan.h</see>.
/// The library stays loaded, because Stan keeps memory for each thread that has called it.
/// </remarks>
internal sealed class StanModel : IDisposable
{
    private readonly nint _library;
    private readonly nint _logDensityGradient;
    private readonly nint _constrain;
    private readonly nint _freeMessage;
    private nint _model;
    private long _rejections;

    public StanModel(string library, string data)
    {
        _library = NativeLibrary.Load(library);
        _logDensityGradient = Find("bs_log_density_gradient");
        _constrain = Find("bs_param_constrain");
        _freeMessage = Find("bs_free_error_msg");
        unsafe
        {
            nint message = 0;
            fixed (byte* text = Encoding.UTF8.GetBytes(data + '\0'))
            {
                _model = ((delegate* unmanaged<byte*, uint, nint*, nint>)Find("bs_model_construct"))(text, 0, &message);
            }

            var problem = TakeMessage(message);
            if (_model == 0)
            {
                throw new InvalidOperationException(problem ?? "BridgeStan could not construct the model.");
            }

            Information = ReadText(((delegate* unmanaged<nint, nint>)Find("bs_model_info"))(_model));
            Coordinates = ((delegate* unmanaged<nint, int>)Find("bs_param_unc_num"))(_model);
            // BridgeStan writes theta[2,3] as theta.2.3.
            Parameters =
            [
                .. ReadText(((delegate* unmanaged<nint, byte, byte, nint>)Find("bs_param_names"))(_model, 1, 0))
                    .Split(',').Select(name => name.Split('.', 2))
                    .Select(parts => parts.Length == 1 ? parts[0] : $"{parts[0]}[{parts[1].Replace('.', ',')}]"),
            ];
        }
    }

    /// <summary>The versions of BridgeStan and Stan, and the options of the compiler.</summary>
    public string Information { get; }

    /// <summary>The number of values that the sampler moves. None of them has a bound.</summary>
    public int Coordinates { get; }

    /// <summary>The parameters and transformed parameters, named as in posteriordb.</summary>
    public ImmutableArray<string> Parameters { get; }

    /// <summary>How often Stan rejected a position.</summary>
    public long Rejections => Interlocked.Read(ref _rejections);

    /// <summary>Why Stan last rejected a position.</summary>
    public string? LastRejection { get; private set; }

    /// <summary>Makes a model whose log density is Stan's, without its constants and with the change of variables.</summary>
    /// <param name="addFactor">Adds another term, as a function of the coordinates. It makes the model wrong on purpose.</param>
    public Model ToModel(Func<Expr, Expr>? addFactor = null)
    {
        var model = new Model();
        var position = model.FreeParameter("position", new Dimension("coordinate", Coordinates));
        // Stan calculates the gradient together with the density, so the first function keeps it for the second.
        model.AddLogDensity(Functions.Custom("Stan", [position], 1,
            (inputs, result, gradient) => result[0] = LogDensity(inputs[0], gradient),
            (_, _, slopes, derivatives, gradient) =>
            {
                for (var i = 0; i < gradient.Length; i++)
                {
                    derivatives[0][i] += slopes[0] * gradient[i];
                }
            },
            workspaceLength: Coordinates));
        if (addFactor is not null)
        {
            model.AddLogDensity(addFactor(position));
        }

        return model;
    }

    /// <summary>Calculates the log density and its gradient. Returns NaN if Stan rejects the position.</summary>
    public double LogDensity(ReadOnlySpan<double> position, Span<double> gradient)
    {
        CheckLength(position.Length, Coordinates);
        CheckLength(gradient.Length, Coordinates);
        unsafe
        {
            double value;
            nint message = 0;
            int status;
            fixed (double* from = position, to = gradient)
            {
                // The two flags leave out the constants and include the change of variables.
                status = ((delegate* unmanaged<nint, byte, byte, double*, double*, double*, nint*, int>)_logDensityGradient)(
                    Model, 1, 1, from, &value, to, &message);
            }

            var problem = TakeMessage(message);
            if (status == 0)
            {
                return value;
            }

            Interlocked.Increment(ref _rejections);
            LastRejection = problem;
            return double.NaN;
        }
    }

    /// <summary>Converts coordinates to the values of <see cref="Parameters"/>.</summary>
    public void Constrain(ReadOnlySpan<double> position, Span<double> values)
    {
        CheckLength(position.Length, Coordinates);
        CheckLength(values.Length, Parameters.Length);
        unsafe
        {
            nint message = 0;
            int status;
            fixed (double* from = position, to = values)
            {
                // The two flags include transformed parameters and leave out generated quantities, which need a generator.
                status = ((delegate* unmanaged<nint, byte, byte, double*, double*, nint, nint*, int>)_constrain)(
                    Model, 1, 0, from, to, 0, &message);
            }

            var problem = TakeMessage(message);
            if (status != 0)
            {
                throw new InvalidOperationException(problem ?? "BridgeStan could not convert the coordinates.");
            }
        }
    }

    public void Dispose()
    {
        if (_model != 0)
        {
            unsafe
            {
                ((delegate* unmanaged<nint, void>)Find("bs_model_destruct"))(_model);
            }

            _model = 0;
        }
    }

    private nint Model
    {
        get
        {
            ObjectDisposedException.ThrowIf(_model == 0, this);
            return _model;
        }
    }

    private nint Find(string function) => NativeLibrary.GetExport(_library, function);

    // Native code would read or write past the end of a span that is too short.
    private static void CheckLength(int length, int expected)
    {
        if (length != expected)
        {
            throw new ArgumentException($"Supply {expected} values, not {length}.");
        }
    }

    private static string ReadText(nint text)
    {
        unsafe
        {
            return Marshal.PtrToStringUTF8(text) ?? "";
        }
    }

    // BridgeStan allocates each message and leaves it to the caller to free.
    private string? TakeMessage(nint message)
    {
        if (message == 0)
        {
            return null;
        }

        var text = ReadText(message);
        unsafe
        {
            ((delegate* unmanaged<nint, void>)_freeMessage)(message);
        }

        return text;
    }
}
